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

        // The sales of the duplicate before the customers: completing, paying or voiding a sale locks the sale and then its customer, so the merge takes
        // them in the same order. A sale created afterwards (offline, under the customer lock) is still moved: the reassignment is a later statement.
        await sales.LockSalesAsync(duplicateId, cancellationToken);

        // Row locks next (in a stable order), so a charge or an earn in flight settles before the balances are read.
        foreach (var id in new[] { duplicateId, targetId }.Order())
        {
            await credit.LockAccountAsync(id, cancellationToken);
        }

        var duplicate = await customers.GetAsync(duplicateId, cancellationToken);
        if (duplicate is null)
        {
            return CustomerErrors.NotFound();
        }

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
        var archived = duplicate.Archive();
        if (archived.IsFailure)
        {
            return CustomerErrors.MergeNotAllowed(archived.Error.Detail ?? "The duplicate customer cannot be archived");
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry("customers.customer.merged", "customer", duplicateId.ToString(), After: new { merged_into = targetId, sales_reassigned = moved }),
            cancellationToken);
        await events.PublishAsync(new CustomerUpdated(targetId, ["merged"]), cancellationToken: cancellationToken);
        return Result.Success();
    }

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
