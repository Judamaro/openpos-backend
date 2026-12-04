// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>
/// What a layaway holds of one variant in one branch (PAG-03 RN-2). The sum of the rows of a branch and variant is the <c>reserved</c> of its stock level;
/// the row is deleted when the layaway is completed or cancelled, which releases exactly what was held.
/// </summary>
public sealed class StockReservation
{
    /// <summary>Required by Entity Framework Core.</summary>
    private StockReservation()
    {
    }

    /// <summary>Gets the layaway sale that holds the stock.</summary>
    public Guid SaleId { get; private set; }

    /// <summary>Gets the variant.</summary>
    public Guid VariantId { get; private set; }

    /// <summary>Gets the branch whose stock is held.</summary>
    public Guid BranchId { get; private set; }

    /// <summary>Gets the quantity held (lines and modifier consumptions of the variant).</summary>
    public decimal Quantity { get; private set; }

    /// <summary>Gets when the stock was reserved.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Builds a reservation.</summary>
    /// <param name="saleId">The layaway sale.</param>
    /// <param name="branchId">The branch.</param>
    /// <param name="variantId">The variant.</param>
    /// <param name="quantity">The quantity held.</param>
    /// <param name="now">Current instant.</param>
    /// <returns>The reservation.</returns>
    public static StockReservation Create(Guid saleId, Guid branchId, Guid variantId, decimal quantity, DateTimeOffset now) =>
        new() { SaleId = saleId, BranchId = branchId, VariantId = variantId, Quantity = quantity, CreatedAt = now };
}
