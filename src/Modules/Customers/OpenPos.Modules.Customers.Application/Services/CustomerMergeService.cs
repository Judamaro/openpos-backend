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
        if (duplicate is null || !duplicate.IsArchived || !HoldsContact(duplicate))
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

        if (!duplicate.IsArchived || !HoldsContact(duplicate))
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

        // A target that cannot receive a merge (missing, system, anonymized, archived) just leaves the duplicate cleared.
        Customer? target = targetId == duplicateId ? null : await customers.GetAsync(targetId, cancellationToken);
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
        await customers.LockKeysAsync(CustomerInputNormalizer.LockKeys(null, null, phoneE164, null), cancellationToken);
        var customer = await customers.GetAsync(customerId, cancellationToken);
        if (customer is null)
        {
            return CustomerErrors.NotFound();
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
}
