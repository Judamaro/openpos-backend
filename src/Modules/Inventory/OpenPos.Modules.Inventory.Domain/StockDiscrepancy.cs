// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>An offline sale that left a negative balance the variant does not allow, waiting for a person to reconcile it (INV-02 RN-4).</summary>
public sealed class StockDiscrepancy : AggregateRoot<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private StockDiscrepancy()
    {
    }

    /// <summary>Gets the branch where the shortfall happened.</summary>
    public Guid BranchId { get; private set; }

    /// <summary>Gets the variant that was oversold.</summary>
    public Guid VariantId { get; private set; }

    /// <summary>Gets the offline sale that caused the shortfall, if known.</summary>
    public Guid? SaleId { get; private set; }

    /// <summary>Gets the quantity sold that stock on hand could not cover.</summary>
    public decimal QuantityShort { get; private set; }

    /// <summary>Gets the lifecycle status.</summary>
    public DiscrepancyStatus Status { get; private set; }

    /// <summary>Gets the user that resolved the discrepancy, if any.</summary>
    public Guid? ResolvedBy { get; private set; }

    /// <summary>Gets the instant the discrepancy was resolved.</summary>
    public DateTimeOffset? ResolvedAt { get; private set; }

    /// <summary>Gets the note left when the discrepancy was resolved.</summary>
    public string? ResolutionNote { get; private set; }

    /// <summary>Opens a discrepancy.</summary>
    /// <param name="branchId">Branch where the shortfall happened.</param>
    /// <param name="variantId">Variant that was oversold.</param>
    /// <param name="saleId">Offline sale that caused it, if known.</param>
    /// <param name="quantityShort">Quantity that stock on hand could not cover.</param>
    /// <returns>The OPEN discrepancy.</returns>
    public static StockDiscrepancy Open(Guid branchId, Guid variantId, Guid? saleId, decimal quantityShort) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            BranchId = branchId,
            VariantId = variantId,
            SaleId = saleId,
            QuantityShort = quantityShort,
            Status = DiscrepancyStatus.Open,
        };

    /// <summary>Marks the discrepancy as reconciled.</summary>
    /// <param name="by">User that resolves it.</param>
    /// <param name="note">Optional explanation, trimmed; blank is stored as null.</param>
    /// <param name="now">Current instant.</param>
    /// <returns>Success, or INVALID_STATE when it is already resolved.</returns>
    public Result Resolve(Guid? by, string? note, DateTimeOffset now)
    {
        if (Status != DiscrepancyStatus.Open)
        {
            return StockDiscrepancyErrors.AlreadyResolved();
        }

        Status = DiscrepancyStatus.Resolved;
        ResolvedBy = by;
        ResolvedAt = now;
        ResolutionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        return Result.Success();
    }
}
