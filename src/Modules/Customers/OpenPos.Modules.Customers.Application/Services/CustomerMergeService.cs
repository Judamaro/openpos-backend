// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.Services;

/// <summary>
/// <see cref="ICustomerMerge"/>: the operations the resolution of a sync conflict needs (OFF-03 RN-4). It runs in the transaction that Sync opened, so a merge
/// that fails halfway leaves nothing behind.
/// </summary>
/// <param name="customers">The customer repository.</param>
/// <param name="credit">The credit repository (balance and row lock).</param>
/// <param name="loyalty">The loyalty repository (balance and row lock).</param>
/// <param name="unitOfWork">The unit of work of the module.</param>
/// <param name="sales">Moves the sales of the duplicate to the target.</param>
/// <param name="audit">The audit log.</param>
/// <param name="events">The integration event bus.</param>
internal sealed class CustomerMergeService(
    ICustomerRepository customers,
    ICustomerCreditRepository credit,
    ILoyaltyRepository loyalty,
    ICustomersUnitOfWork unitOfWork,
    ISaleCustomerReassignment sales,
    IAuditLog audit,
    IEventBus events) : ICustomerMerge
{
    /// <inheritdoc />
    public async Task<Result> MergeAsync(Guid duplicateId, Guid targetId, MergeContact? requiredContact = null, CancellationToken cancellationToken = default)
    {
        if (duplicateId == targetId)
        {
            return CustomerErrors.MergeNotAllowed("A customer cannot be merged into itself");
        }

        // Lock order (as in every writer of a contact): the advisory locks of the contact, then the rows. The duplicate gives its contact to the target, so a push that
        // creates a customer with the same values waits for the merge (and finds the target as owner) or commits its CUSTOMER_DUPLICATE conflict before it.
        Customer? unlocked = await customers.GetAsync(duplicateId, cancellationToken);
        if (unlocked is null)
        {
            return CustomerErrors.NotFound();
        }

        await customers.LockKeysAsync(ContactLockKeys(unlocked), cancellationToken);

        // The sales of the duplicate before the customers: completing, paying or voiding a sale locks the sale and then its customer, so the merge takes
        // them in the same order. A sale created afterwards (offline, under the customer lock) is still moved: the reassignment is a later statement.
        await sales.LockSalesAsync(duplicateId, cancellationToken);

        // Row locks next (in a stable order), so a charge or an earn in flight settles before the balances are read.
        foreach (var id in new[] { duplicateId, targetId }.Order())
        {
            await credit.LockAccountAsync(id, cancellationToken);
        }

        // What was read before the locks may be stale: reload. Taking more advisory keys now would be out of order and while holding the rows, so if the contact
        // changed in between nothing more is locked: the caller retries.
        IReadOnlyCollection<string> lockedKeys = ContactLockKeys(unlocked);
        await customers.ReloadAsync(unlocked, cancellationToken);
        if (!ContactLockKeys(unlocked).All(lockedKeys.Contains))
        {
            unitOfWork.DiscardChanges();
            return CustomerErrors.ContactChangedConcurrently();
        }

        var duplicate = unlocked;
        var target = await customers.GetAsync(targetId, cancellationToken);

        // The target may be a tracked entity read earlier in this context (the repair job reuses one): its status and contact are judged as they are under the locks.
        if (target is not null)
        {
            await customers.ReloadAsync(target, cancellationToken);
        }

        if (target is null || target.IsSystem || target.IsAnonymized || target.IsArchived)
        {
            return CustomerErrors.MergeNotAllowed("The customer to merge into does not exist or cannot receive a merge");
        }

        // The default target is judged on its row as it is now, under the lock: it may have changed its phone or e-mail since the conflict was raised.
        if (requiredContact is not null && !Holds(target, requiredContact))
        {
            return CustomerErrors.MergeTargetStale();
        }

        if (duplicate.IsSystem || duplicate.IsAnonymized || duplicate.IsArchived)
        {
            return CustomerErrors.MergeNotAllowed("The duplicate customer cannot be merged");
        }

        // Any entry, not only a balance: a later void of a sale charged to the duplicate would otherwise refund an archived customer.
        if (await credit.HasEntriesAsync(duplicateId, cancellationToken))
        {
            return CustomerErrors.MergeNotAllowed("The duplicate customer has store-credit entries");
        }

        // Same rule for the points: the ledger reconciles row by row, so the history cannot be moved and an archived customer cannot keep it.
        if (await loyalty.HasEntriesAsync(duplicateId, cancellationToken))
        {
            return CustomerErrors.MergeNotAllowed("The duplicate customer has loyalty-ledger entries");
        }

        var moved = await sales.ReassignAsync(duplicateId, targetId, cancellationToken);
        var (documentType, documentNumber, phone, email) = (duplicate.DocumentType, duplicate.DocumentNumber, duplicate.PhoneE164, duplicate.Email);
        var archived = duplicate.Archive();
        if (archived.IsFailure)
        {
            return CustomerErrors.MergeNotAllowed(archived.Error.Detail ?? "The duplicate customer cannot be archived");
        }

        // The unique indexes are not deferrable: the duplicate lets go of its values (saved) before the target takes them.
        await unitOfWork.SaveChangesAsync(cancellationToken);
        Result<IReadOnlyList<string>> given = await GiveContactAsync(target, documentType, documentNumber, phone, email, cancellationToken);
        if (given.IsFailure)
        {
            return given.Error;
        }

        await audit.RecordAsync(
            new AuditEntry("customers.customer.merged", "customer", duplicateId.ToString(), After: new { merged_into = targetId, sales_reassigned = moved, moved_fields = given.Value }),
            cancellationToken);
        await events.PublishAsync(new CustomerUpdated(targetId, ["merged", .. given.Value]), cancellationToken: cancellationToken);
        return Result.Success();
    }

    /// <inheritdoc />
    public async Task<Result> ReleaseArchivedContactAsync(Guid duplicateId, Guid targetId, CancellationToken cancellationToken = default)
    {
        Customer? duplicate = await customers.GetAsync(duplicateId, cancellationToken);
        if (duplicate is null)
        {
            return Result.Success();
        }

        // The caller may run many releases on one context and roll some back: a tracked copy can show a contact already cleared in a transaction that
        // did not commit, so the decision is taken on the row as stored.
        await customers.ReloadAsync(duplicate, cancellationToken);
        if (!duplicate.IsArchived)
        {
            return Result.Success();
        }

        // Same lock order as the merge: the advisory keys of the contact, then the rows (the duplicate and the target, sorted), then a reload.
        IReadOnlyCollection<string> lockedKeys = ContactLockKeys(duplicate);
        await customers.LockKeysAsync(lockedKeys, cancellationToken);
        foreach (var id in new[] { duplicateId, targetId }.Distinct().Order())
        {
            await credit.LockAccountAsync(id, cancellationToken);
        }

        await customers.ReloadAsync(duplicate, cancellationToken);
        if (!ContactLockKeys(duplicate).All(lockedKeys.Contains))
        {
            unitOfWork.DiscardChanges();
            return CustomerErrors.ContactChangedConcurrently();
        }

        if (!duplicate.IsArchived)
        {
            return Result.Success();
        }

        // The target is judged on its row under the locks: a tracked copy from an earlier customer of the same context may be stale.
        Customer? target = targetId == duplicateId ? null : await customers.GetAsync(targetId, cancellationToken);
        if (target is not null)
        {
            await customers.ReloadAsync(target, cancellationToken);
        }

        // A survivor anonymized before the cascade existed (0.6.x) never erased the archived duplicate, and nothing else will: the anonymize endpoint refuses archived
        // customers. It is erased here even when it holds no contact.
        if (target is { IsAnonymized: true })
        {
            return await AnonymizeLockedArchivedAsync(duplicate, cancellationToken);
        }

        if (!HoldsContact(duplicate))
        {
            return Result.Success();
        }

        var (documentType, documentNumber, phone, email) = (duplicate.DocumentType, duplicate.DocumentNumber, duplicate.PhoneE164, duplicate.Email);
        Result released = duplicate.ReleaseArchivedContact();
        if (released.IsFailure)
        {
            return released.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        // A target that cannot receive a merge (missing, system, archived) just leaves the duplicate cleared.
        IReadOnlyList<string> movedFields = [];
        if (target is not null && !target.IsSystem && !target.IsAnonymized && !target.IsArchived)
        {
            Result<IReadOnlyList<string>> given = await GiveContactAsync(target, documentType, documentNumber, phone, email, cancellationToken);
            if (given.IsFailure)
            {
                return given.Error;
            }

            movedFields = given.Value;
        }

        await audit.RecordAsync(
            new AuditEntry("customers.customer.archived_contact_released", "customer", duplicateId.ToString(), After: new { merged_into = targetId, moved_fields = movedFields }),
            cancellationToken);
        if (movedFields.Count > 0)
        {
            await events.PublishAsync(new CustomerUpdated(targetId, [.. movedFields]), cancellationToken: cancellationToken);
        }

        return Result.Success();
    }

    /// <summary>
    /// Gives the target the document (type and number together), the phone and the e-mail of the duplicate that it lacks, as long as no other customer holds the
    /// value (the unique indexes make that a defensive check: the contact advisory locks are held). The duplicate was already saved without them.
    /// </summary>
    private async Task<Result<IReadOnlyList<string>>> GiveContactAsync(Customer target, string? documentType, string? documentNumber, string? phone, string? email, CancellationToken cancellationToken)
    {
        var document = target.DocumentNumber is null && documentType is not null && documentNumber is not null
            && await customers.FindDuplicateAsync(documentType, documentNumber, null, null, target.Id, cancellationToken) is null;
        var givePhone = target.PhoneE164 is null && phone is not null
            && await customers.FindDuplicateAsync(null, null, phone, null, target.Id, cancellationToken) is null;
        var giveEmail = target.Email is null && email is not null
            && await customers.FindDuplicateAsync(null, null, null, email, target.Id, cancellationToken) is null;
        if (!document && !givePhone && !giveEmail)
        {
            return Result<IReadOnlyList<string>>.Success([]);
        }

        Result<IReadOnlyList<string>> changed = target.Update(
            new CustomerPatch(
                DocumentType: document ? Patchable<string?>.Of(documentType) : default,
                DocumentNumber: document ? Patchable<string?>.Of(documentNumber) : default,
                PhoneE164: givePhone ? Patchable<string?>.Of(phone) : default,
                Email: giveEmail ? Patchable<string?>.Of(email) : default),
            DateTimeOffset.UtcNow);
        if (changed.IsFailure)
        {
            unitOfWork.DiscardChanges();
            return changed.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return changed;
    }

    private static bool HoldsContact(Customer customer) =>
        customer.DocumentNumber is not null || customer.PhoneE164 is not null || customer.Email is not null;

    private static IReadOnlyCollection<string> ContactLockKeys(Customer customer) =>
        CustomerInputNormalizer.LockKeys(customer.DocumentType, customer.DocumentNumber, customer.PhoneE164, customer.Email?.ToLowerInvariant());

    private static bool Holds(Customer customer, MergeContact contact) =>
        (contact.PhoneE164 is not null && customer.PhoneE164 == contact.PhoneE164)
        || (contact.Email is not null && string.Equals(customer.Email, contact.Email, StringComparison.OrdinalIgnoreCase));

    /// <inheritdoc />
    public async Task<Result> SetPhoneAsync(Guid customerId, string phoneE164, CancellationToken cancellationToken = default)
    {
        var customer = await customers.GetAsync(customerId, cancellationToken);
        if (customer is null)
        {
            return CustomerErrors.NotFound();
        }

        // The phone that comes in and the contact the customer holds now (the phone may be replaced), in one sorted call like UpdateCustomerCommand: a push that
        // locked the old phone and found this customer as its owner must commit before the phone is replaced.
        IReadOnlyCollection<string> lockedKeys = [.. CustomerInputNormalizer.LockKeys(null, null, phoneE164, null).Union(ContactLockKeys(customer))];
        await customers.LockKeysAsync(lockedKeys, cancellationToken);

        // What was read before the locks may be stale: reload. More advisory keys cannot be taken now (out of order), so a contact that changed in between is a retry.
        await customers.ReloadAsync(customer, cancellationToken);
        if (!ContactLockKeys(customer).All(lockedKeys.Contains))
        {
            unitOfWork.DiscardChanges();
            return CustomerErrors.ContactChangedConcurrently();
        }

        if (await customers.FindDuplicateAsync(null, null, phoneE164, null, customerId, cancellationToken) is { } owner)
        {
            return CustomerErrors.PhoneTaken(owner.ExistingId);
        }

        Result<IReadOnlyList<string>> changed = customer.Update(new CustomerPatch(PhoneE164: Patchable<string?>.Of(phoneE164)), DateTimeOffset.UtcNow);
        if (changed.IsFailure)
        {
            unitOfWork.DiscardChanges();
            return changed.Error;
        }

        if (changed.Value.Count > 0)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await audit.RecordAsync(new AuditEntry("customers.customer.updated", "customer", customerId.ToString(), After: new { changed_fields = changed.Value, source = "sync_conflict" }), cancellationToken);
            await events.PublishAsync(new CustomerUpdated(customerId, changed.Value), cancellationToken: cancellationToken);
        }

        return Result.Success();
    }

    /// <inheritdoc />
    public async Task<Result> AnonymizeArchivedAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        Customer? customer = await customers.GetAsync(customerId, cancellationToken);
        if (customer is null || !customer.IsArchived)
        {
            return Result.Success();
        }

        // Standard lock order: the advisory keys of the contact (an archived customer normally holds none), then the row, then a reload.
        IReadOnlyCollection<string> lockedKeys = ContactLockKeys(customer);
        await customers.LockKeysAsync(lockedKeys, cancellationToken);
        if (await credit.LockAccountAsync(customerId, cancellationToken) is null)
        {
            return Result.Success();
        }

        await customers.ReloadAsync(customer, cancellationToken);
        if (!ContactLockKeys(customer).All(lockedKeys.Contains))
        {
            unitOfWork.DiscardChanges();
            return CustomerErrors.ContactChangedConcurrently();
        }

        if (!customer.IsArchived)
        {
            return Result.Success();
        }

        return await AnonymizeLockedArchivedAsync(customer, cancellationToken);
    }

    /// <summary>Anonymizes an archived customer whose locks are held and whose row was reloaded: saves, audits it as <c>merged_into_anonymized</c> and publishes <see cref="CustomerAnonymized"/>.</summary>
    private async Task<Result> AnonymizeLockedArchivedAsync(Customer customer, CancellationToken cancellationToken)
    {
        Result anonymized = customer.Anonymize(DateTimeOffset.UtcNow);
        if (anonymized.IsFailure)
        {
            return anonymized.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry("customers.customer.anonymized", "customer", customer.Id.ToString(), After: new { source = "merged_into_anonymized" }),
            cancellationToken);
        await events.PublishAsync(new CustomerAnonymized(customer.Id), cancellationToken: cancellationToken);
        return Result.Success();
    }
}
