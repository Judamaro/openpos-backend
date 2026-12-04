// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Contracts;

/// <summary>
/// Public API of the loyalty ledger of the customers (CLI-03). Every write runs in the caller's transaction and takes the row lock of the customer
/// (<c>SELECT ... FOR UPDATE</c>) before it reads the balance, so two sales of the same customer are serialized. The writes are idempotent per sale.
/// </summary>
public interface ICustomerLoyaltyLedger
{
    /// <summary>The rules of the program.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The program.</returns>
    Task<LoyaltyProgram> GetProgramAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Checks, without locking, that the customer can redeem <paramref name="points"/> and gives the discount they are worth (CLI-03 RN-3). Fails with
    /// LOYALTY_DISABLED, CUSTOMER_REQUIRED (the system customer) or INSUFFICIENT_POINTS.
    /// </summary>
    /// <param name="customerId">The customer of the sale.</param>
    /// <param name="points">The points to redeem.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The quote, or the error.</returns>
    Task<Result<LoyaltyRedemptionQuote>> QuoteRedemptionAsync(Guid customerId, int points, CancellationToken cancellationToken = default);

    /// <summary>
    /// Redeems the points of a sale being completed, under the row lock of the customer: the balance and the minimum are checked again (RN-3). Fails
    /// with INSUFFICIENT_POINTS or LOYALTY_DISABLED, which reject the sale.
    /// </summary>
    /// <param name="customerId">The customer of the sale.</param>
    /// <param name="saleId">The sale being completed.</param>
    /// <param name="points">The points to redeem.</param>
    /// <param name="amount">The discount they gave.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The balance after the redemption, or the error.</returns>
    Task<Result<int>> RedeemAsync(Guid customerId, Guid saleId, int points, decimal amount, CancellationToken cancellationToken = default);

    /// <summary>
    /// Earns the points of a completed sale: <c>floor(basis / amount_per_point)</c> when the program is on and the customer is not the system one (RN-2).
    /// </summary>
    /// <param name="customerId">The customer of the sale.</param>
    /// <param name="saleId">The sale being completed.</param>
    /// <param name="basis">The total of the sale net of what was paid with STORE_CREDIT.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The points earned and the balance after them, or <c>null</c> when nothing was earned.</returns>
    Task<LoyaltyEarned?> EarnAsync(Guid customerId, Guid saleId, decimal basis, CancellationToken cancellationToken = default);

    /// <summary>Writes the reversal of what a voided sale earned and gives back what it redeemed (RN-4); does nothing when it never moved points or was already reversed.</summary>
    /// <param name="saleId">The voided sale.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success.</returns>
    Task<Result> ReverseSaleAsync(Guid saleId, CancellationToken cancellationToken = default);

    /// <summary>What a sale earned and the balance right after, for the receipt.</summary>
    /// <param name="saleId">The sale.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The points earned and the balance after them, or <c>null</c> when the sale earned none.</returns>
    Task<LoyaltyEarned?> GetEarnedBySaleAsync(Guid saleId, CancellationToken cancellationToken = default);
}

/// <summary>The rules of the loyalty program.</summary>
/// <param name="Enabled">Whether the program is on.</param>
/// <param name="AmountPerPoint">How much of the total paid earns one point.</param>
/// <param name="PointValue">What a point is worth when redeemed.</param>
/// <param name="MinPointsToRedeem">The fewest points that can be redeemed.</param>
public sealed record LoyaltyProgram(bool Enabled, decimal AmountPerPoint, decimal PointValue, int MinPointsToRedeem);

/// <summary>The discount that some points are worth.</summary>
/// <param name="Points">The points.</param>
/// <param name="Amount">The discount: points times the value of a point.</param>
/// <param name="PointValue">What a point is worth.</param>
/// <param name="Balance">The points the customer has.</param>
public sealed record LoyaltyRedemptionQuote(int Points, decimal Amount, decimal PointValue, int Balance);

/// <summary>The points a sale earned.</summary>
/// <param name="Points">The points earned.</param>
/// <param name="BalanceAfter">The balance after the earn.</param>
public sealed record LoyaltyEarned(int Points, int BalanceAfter);
