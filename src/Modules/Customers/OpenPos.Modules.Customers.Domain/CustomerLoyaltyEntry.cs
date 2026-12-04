// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Domain;

/// <summary>
/// An immutable line of the loyalty ledger of a customer (CLI-03 RN-2). <see cref="Points"/> is signed (EARN, REFUND positive; REDEEM, REVERSAL
/// negative; ADJUSTMENT either) and <see cref="BalanceAfter"/> is the balance once the line applies, written under the row lock of the customer.
/// </summary>
public sealed class CustomerLoyaltyEntry : Entity<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private CustomerLoyaltyEntry()
    {
    }

    /// <summary>Gets the position of the line in the ledger of the customer: a store-generated identity, assigned under the row lock of the customer, so its order is the ledger order.</summary>
    public long Seq { get; private set; }

    /// <summary>Gets the customer.</summary>
    public Guid CustomerId { get; private set; }

    /// <summary>Gets the kind of the line.</summary>
    public LoyaltyEntryType Type { get; private set; }

    /// <summary>Gets the signed points of the line.</summary>
    public int Points { get; private set; }

    /// <summary>Gets the balance of points after this line.</summary>
    public int BalanceAfter { get; private set; }

    /// <summary>Gets the sale of an earn, redemption, reversal or refund.</summary>
    public Guid? SaleId { get; private set; }

    /// <summary>Gets the reason of an adjustment.</summary>
    public string? Note { get; private set; }

    /// <summary>Builds the points earned by a sale.</summary>
    /// <param name="customerId">The customer.</param>
    /// <param name="saleId">The sale.</param>
    /// <param name="points">The points earned, positive.</param>
    /// <param name="balanceAfter">The balance after the earn.</param>
    /// <returns>The line.</returns>
    public static CustomerLoyaltyEntry Earn(Guid customerId, Guid saleId, int points, int balanceAfter) =>
        new() { Id = Guid.CreateVersion7(), CustomerId = customerId, Type = LoyaltyEntryType.Earn, Points = points, BalanceAfter = balanceAfter, SaleId = saleId };

    /// <summary>Builds the points redeemed in a sale.</summary>
    /// <param name="customerId">The customer.</param>
    /// <param name="saleId">The sale.</param>
    /// <param name="points">The points redeemed, positive (stored negative).</param>
    /// <param name="balanceAfter">The balance after the redemption.</param>
    /// <returns>The line.</returns>
    public static CustomerLoyaltyEntry Redeem(Guid customerId, Guid saleId, int points, int balanceAfter) =>
        new() { Id = Guid.CreateVersion7(), CustomerId = customerId, Type = LoyaltyEntryType.Redeem, Points = -points, BalanceAfter = balanceAfter, SaleId = saleId };

    /// <summary>Builds the reversal of the points earned by a voided sale.</summary>
    /// <param name="customerId">The customer.</param>
    /// <param name="saleId">The voided sale.</param>
    /// <param name="points">The points that were earned, positive (stored negative).</param>
    /// <param name="balanceAfter">The balance after the reversal (it may be negative).</param>
    /// <returns>The line.</returns>
    public static CustomerLoyaltyEntry Reversal(Guid customerId, Guid saleId, int points, int balanceAfter) =>
        new() { Id = Guid.CreateVersion7(), CustomerId = customerId, Type = LoyaltyEntryType.Reversal, Points = -points, BalanceAfter = balanceAfter, SaleId = saleId };

    /// <summary>Builds the return of the points a voided sale had redeemed.</summary>
    /// <param name="customerId">The customer.</param>
    /// <param name="saleId">The voided sale.</param>
    /// <param name="points">The points that were redeemed, positive.</param>
    /// <param name="balanceAfter">The balance after the refund.</param>
    /// <returns>The line.</returns>
    public static CustomerLoyaltyEntry Refund(Guid customerId, Guid saleId, int points, int balanceAfter) =>
        new() { Id = Guid.CreateVersion7(), CustomerId = customerId, Type = LoyaltyEntryType.Refund, Points = points, BalanceAfter = balanceAfter, SaleId = saleId };

    /// <summary>Builds a manual adjustment.</summary>
    /// <param name="customerId">The customer.</param>
    /// <param name="points">The signed points.</param>
    /// <param name="balanceAfter">The balance after the adjustment.</param>
    /// <param name="reason">The reason.</param>
    /// <returns>The line.</returns>
    public static CustomerLoyaltyEntry Adjustment(Guid customerId, int points, int balanceAfter, string reason) =>
        new() { Id = Guid.CreateVersion7(), CustomerId = customerId, Type = LoyaltyEntryType.Adjustment, Points = points, BalanceAfter = balanceAfter, Note = reason.Trim() };
}
