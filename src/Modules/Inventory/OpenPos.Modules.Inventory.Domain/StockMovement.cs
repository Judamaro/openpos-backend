// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>An immutable entry of the stock ledger. Never updated or deleted.</summary>
public sealed class StockMovement
{
    /// <summary>Required by Entity Framework Core.</summary>
    private StockMovement()
    {
    }

    /// <summary>Gets the identifier of the movement.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the branch whose stock moved.</summary>
    public Guid BranchId { get; private set; }

    /// <summary>Gets the variant whose stock moved.</summary>
    public Guid VariantId { get; private set; }

    /// <summary>Gets the kind of movement.</summary>
    public MovementType Type { get; private set; }

    /// <summary>Gets the signed quantity: positive adds stock, negative removes it.</summary>
    public decimal Quantity { get; private set; }

    /// <summary>Gets the unit cost of the movement (the average cost for exits).</summary>
    public decimal UnitCost { get; private set; }

    /// <summary>Gets the on-hand balance right after the movement.</summary>
    public decimal BalanceAfter { get; private set; }

    /// <summary>Gets the kind of document that caused the movement (for example <c>SALE</c>), if any.</summary>
    public string? SourceType { get; private set; }

    /// <summary>Gets the identifier of the document that caused the movement, if any.</summary>
    public Guid? SourceId { get; private set; }

    /// <summary>Gets the adjustment reason code, when the movement comes from an adjustment.</summary>
    public string? ReasonCode { get; private set; }

    /// <summary>Gets the free-text note of the movement.</summary>
    public string? Note { get; private set; }

    /// <summary>Gets the user that caused the movement, if known.</summary>
    public Guid? CreatedBy { get; private set; }

    /// <summary>Gets the instant the movement was recorded.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Gets a value indicating whether the movement comes from a sale made offline.</summary>
    public bool OfflineOrigin { get; private set; }

    /// <summary>Builds the ledger row of a movement already applied to a stock level.</summary>
    /// <param name="branchId">Branch whose stock moved.</param>
    /// <param name="variantId">Variant whose stock moved.</param>
    /// <param name="applied">What the stock level reported when it applied the movement.</param>
    /// <param name="sourceType">Kind of document that caused the movement.</param>
    /// <param name="sourceId">Identifier of that document.</param>
    /// <param name="reasonCode">Adjustment reason code, if any.</param>
    /// <param name="note">Free-text note.</param>
    /// <param name="createdBy">User that caused the movement.</param>
    /// <param name="createdAt">Instant of the movement.</param>
    /// <param name="offlineOrigin">Whether the movement comes from an offline sale.</param>
    /// <returns>The new ledger entry.</returns>
    public static StockMovement Record(
        Guid branchId,
        Guid variantId,
        AppliedMovement applied,
        string? sourceType,
        Guid? sourceId,
        string? reasonCode,
        string? note,
        Guid? createdBy,
        DateTimeOffset createdAt,
        bool offlineOrigin) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            BranchId = branchId,
            VariantId = variantId,
            Type = applied.Type,
            Quantity = applied.Quantity,
            UnitCost = applied.UnitCost,
            BalanceAfter = applied.BalanceAfter,
            SourceType = sourceType,
            SourceId = sourceId,
            ReasonCode = reasonCode,
            Note = note,
            CreatedBy = createdBy,
            CreatedAt = createdAt,
            OfflineOrigin = offlineOrigin,
        };
}
