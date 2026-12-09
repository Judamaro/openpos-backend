// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.Credit;

/// <summary>
/// <see cref="ICustomerCreditLedger"/>: the charges and the reversals of the sales, written in the caller's transaction under the row lock of the
/// customer (CLI-04 RN-3 and RN-4). The lock is taken before the balance is read, so the limit check and the insert of two simultaneous sales do not
/// interleave.
/// </summary>
/// <param name="credit">The credit repository.</param>
/// <param name="unitOfWork">The unit of work of the module.</param>
/// <param name="events">The integration event bus.</param>
internal sealed class CustomerCreditLedgerService(ICustomerCreditRepository credit, ICustomersUnitOfWork unitOfWork, IEventBus events) : ICustomerCreditLedger
{
    /// <inheritdoc />
    public async Task<Result<CreditChargeResult>> ChargeSaleAsync(Guid customerId, Guid saleId, decimal amount, CancellationToken cancellationToken = default)
    {
        if (amount <= 0m || !CreditRules.IsValidScale(amount))
        {
            return CustomerErrors.CreditAmountInvalid();
        }

        var account = await credit.LockAccountAsync(customerId, cancellationToken);
        if (account is null)
        {
            return CustomerErrors.NotFound();
        }

        if (await credit.FindBySaleAsync(saleId, CreditEntryType.Charge, cancellationToken) is { } existing)
        {
            return new CreditChargeResult(existing.BalanceAfter, CreditRules.Available(account.Enabled, account.Limit, account.Balance));
        }

        var allowed = CreditRules.CheckCharge(account, amount);
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        var balanceAfter = account.Balance + amount;
        var entry = CustomerCreditEntry.Charge(customerId, saleId, amount, balanceAfter);
        credit.Add(entry);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await events.PublishAsync(new CustomerCreditCharged(customerId, entry.Id, saleId, amount, balanceAfter), cancellationToken: cancellationToken);
        return new CreditChargeResult(balanceAfter, CreditRules.Available(account.Enabled, account.Limit, balanceAfter));
    }

    /// <inheritdoc />
    public async Task<Result> ReverseSaleChargeAsync(Guid saleId, CancellationToken cancellationToken = default)
    {
        if (await credit.FindBySaleAsync(saleId, CreditEntryType.Charge, cancellationToken) is not { } charge)
        {
            return Result.Success();
        }

        var account = await credit.LockAccountAsync(charge.CustomerId, cancellationToken);
        if (account is null || await credit.FindBySaleAsync(saleId, CreditEntryType.Reversal, cancellationToken) is not null)
        {
            return Result.Success();
        }

        credit.Add(CustomerCreditEntry.Reversal(charge.CustomerId, saleId, charge.Amount, account.Balance - charge.Amount));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }

    /// <inheritdoc />
    public async Task<Result<decimal>> CreditCancelledLayawayAsync(Guid customerId, Guid saleId, decimal amount, CancellationToken cancellationToken = default)
    {
        if (amount <= 0m || !CreditRules.IsValidScale(amount))
        {
            return CustomerErrors.CreditAmountInvalid();
        }

        var account = await credit.LockAccountAsync(customerId, cancellationToken);
        if (account is null)
        {
            return CustomerErrors.NotFound();
        }

        if (await credit.FindBySaleAsync(saleId, CreditEntryType.Adjustment, cancellationToken) is { } existing)
        {
            return existing.BalanceAfter;
        }

        if (account.IsSystem)
        {
            return CustomerErrors.CreditCustomerRequired();
        }

        if (account.IsAnonymized || account.IsArchived || !account.Enabled)
        {
            return CustomerErrors.CreditNotAllowed(account.IsAnonymized ? "An anonymized customer cannot receive store credit" : account.IsArchived ? "A merged (archived) customer cannot receive store credit" : "The customer does not have credit enabled");
        }

        var balanceAfter = account.Balance - amount;
        var entry = CustomerCreditEntry.Adjustment(customerId, -amount, balanceAfter, "Layaway cancelled: amount paid credited to the account", saleId);
        credit.Add(entry);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await events.PublishAsync(new CustomerCreditAdjusted(customerId, entry.Id, -amount, balanceAfter, entry.Note!), cancellationToken: cancellationToken);
        return balanceAfter;
    }

    /// <inheritdoc />
    public async Task<decimal?> GetBalanceAfterSaleChargeAsync(Guid saleId, CancellationToken cancellationToken = default) =>
        (await credit.FindBySaleAsync(saleId, CreditEntryType.Charge, cancellationToken))?.BalanceAfter;
}
