// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.Loyalty;

/// <summary>
/// <see cref="ICustomerLoyaltyLedger"/>: the earns, redemptions and reversals of the sales, written in the caller's transaction under the row lock of
/// the customer (CLI-03 RN-2 to RN-4). The lock is taken before the balance is read, so the check and the insert of two simultaneous sales of the same
/// customer do not interleave.
/// </summary>
/// <param name="loyalty">The loyalty repository.</param>
/// <param name="unitOfWork">The unit of work of the module.</param>
/// <param name="events">The integration event bus.</param>
internal sealed class LoyaltyLedgerService(ILoyaltyRepository loyalty, ICustomersUnitOfWork unitOfWork, IEventBus events) : ICustomerLoyaltyLedger
{
    /// <inheritdoc />
    public async Task<LoyaltyProgram> GetProgramAsync(CancellationToken cancellationToken = default)
    {
        var (settings, _) = await loyalty.GetSettingsAsync(cancellationToken);
        return new LoyaltyProgram(settings.Enabled, settings.AmountPerPoint, settings.PointValue, settings.MinPointsToRedeem);
    }

    /// <inheritdoc />
    public async Task<Result<LoyaltyRedemptionQuote>> QuoteRedemptionAsync(Guid customerId, int points, CancellationToken cancellationToken = default)
    {
        var (settings, _) = await loyalty.GetSettingsAsync(cancellationToken);
        var account = await loyalty.GetAccountAsync(customerId, cancellationToken);
        var checkedAccount = CheckAccount(settings.ToView(), account);
        if (checkedAccount.IsFailure)
        {
            return checkedAccount.Error;
        }

        var allowed = LoyaltyRules.CheckRedeem(settings.ToView(), account!.Balance, points);
        return allowed.IsFailure
            ? allowed.Error
            : new LoyaltyRedemptionQuote(points, LoyaltyRules.Value(points, settings.PointValue), settings.PointValue, account.Balance);
    }

    /// <inheritdoc />
    public async Task<Result<int>> RedeemAsync(Guid customerId, Guid saleId, int points, decimal amount, CancellationToken cancellationToken = default)
    {
        var (settings, _) = await loyalty.GetSettingsAsync(cancellationToken);
        var account = await loyalty.LockAccountAsync(customerId, cancellationToken);
        if (await loyalty.FindBySaleAsync(saleId, LoyaltyEntryType.Redeem, cancellationToken) is { } existing)
        {
            return existing.BalanceAfter;
        }

        var checkedAccount = CheckAccount(settings.ToView(), account);
        if (checkedAccount.IsFailure)
        {
            return checkedAccount.Error;
        }

        var allowed = LoyaltyRules.CheckRedeem(settings.ToView(), account!.Balance, points);
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        var balanceAfter = LoyaltyRules.ClampBalance((long)account.Balance - points);
        var entry = CustomerLoyaltyEntry.Redeem(customerId, saleId, points, balanceAfter);
        loyalty.Add(entry);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await events.PublishAsync(new LoyaltyPointsRedeemed(customerId, entry.Id, saleId, points, amount, balanceAfter), cancellationToken: cancellationToken);
        return balanceAfter;
    }

    /// <inheritdoc />
    public async Task<LoyaltyEarned?> EarnAsync(Guid customerId, Guid saleId, decimal basis, CancellationToken cancellationToken = default)
    {
        var (settings, _) = await loyalty.GetSettingsAsync(cancellationToken);
        var asked = settings.Enabled ? LoyaltyRules.Earned(basis, settings.AmountPerPoint) : 0;
        if (asked == 0 || customerId == CustomerIds.ConsumidorFinal)
        {
            return null;
        }

        var account = await loyalty.LockAccountAsync(customerId, cancellationToken);
        if (account is null || account.IsSystem || account.IsAnonymized || account.IsArchived)
        {
            return null;
        }

        if (await loyalty.FindBySaleAsync(saleId, LoyaltyEntryType.Earn, cancellationToken) is { } existing)
        {
            return new LoyaltyEarned(existing.Points, existing.BalanceAfter);
        }

        // The balance never goes over MaxPoints: the points are capped, and a sale that would earn nothing is an earn of 0.
        var points = LoyaltyRules.CapEarn(account.Balance, asked);
        if (points == 0)
        {
            return null;
        }

        var balanceAfter = account.Balance + points;
        var entry = CustomerLoyaltyEntry.Earn(customerId, saleId, points, balanceAfter);
        loyalty.Add(entry);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await events.PublishAsync(new LoyaltyPointsEarned(customerId, entry.Id, saleId, points, balanceAfter), cancellationToken: cancellationToken);
        return new LoyaltyEarned(points, balanceAfter);
    }

    /// <inheritdoc />
    public async Task<Result> ReverseSaleAsync(Guid saleId, CancellationToken cancellationToken = default)
    {
        var earned = await loyalty.FindBySaleAsync(saleId, LoyaltyEntryType.Earn, cancellationToken);
        var redeemed = await loyalty.FindBySaleAsync(saleId, LoyaltyEntryType.Redeem, cancellationToken);
        var customerId = earned?.CustomerId ?? redeemed?.CustomerId;
        if (customerId is not { } id)
        {
            return Result.Success();
        }

        var account = await loyalty.LockAccountAsync(id, cancellationToken);
        if (account is null)
        {
            return Result.Success();
        }

        long balance = account.Balance;
        var written = false;
        if (earned is not null && await loyalty.FindBySaleAsync(saleId, LoyaltyEntryType.Reversal, cancellationToken) is null)
        {
            // The balance can go negative when the customer already spent what the voided sale had earned: it is reported, not blocked (RN-2).
            // The stored delta is what the clamped balance actually moved, so every row reconciles with the one before it; it is never of the wrong
            // sign (a balance already outside the range is not pulled back by a reversal) and may be 0, which still marks the sale as reversed.
            var after = (int)Math.Min(balance, LoyaltyRules.ClampBalance(balance - earned.Points));
            loyalty.Add(CustomerLoyaltyEntry.Reversal(id, saleId, (int)(balance - after), after));
            balance = after;
            written = true;
        }

        if (redeemed is not null && await loyalty.FindBySaleAsync(saleId, LoyaltyEntryType.Refund, cancellationToken) is null)
        {
            var after = (int)Math.Max(balance, LoyaltyRules.ClampBalance(balance - redeemed.Points));
            loyalty.Add(CustomerLoyaltyEntry.Refund(id, saleId, (int)(after - balance), after));
            balance = after;
            written = true;
        }

        if (written)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }

    /// <inheritdoc />
    public async Task<LoyaltyEarned?> GetEarnedBySaleAsync(Guid saleId, CancellationToken cancellationToken = default) =>
        await loyalty.FindBySaleAsync(saleId, LoyaltyEntryType.Earn, cancellationToken) is { } earned ? new LoyaltyEarned(earned.Points, earned.BalanceAfter) : null;

    private static Result CheckAccount(LoyaltyProgramView program, LoyaltyAccount? account)
    {
        if (!program.Enabled)
        {
            return CustomerErrors.LoyaltyDisabled();
        }

        if (account is null)
        {
            return CustomerErrors.NotFound();
        }

        if (account.IsSystem)
        {
            return CustomerErrors.LoyaltyCustomerRequired();
        }

        return account.IsAnonymized || account.IsArchived ? CustomerErrors.LoyaltyNotAllowed() : Result.Success();
    }
}
