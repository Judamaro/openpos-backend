// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Modules.Inventory.Domain;

/// <summary>An immutable entry of the stock ledger. Never updated or deleted.</summary>
public sealed class StockMovement
{
    private StockMovement()
    {
    }

    public Guid Id { get; private set; }

    public Guid BranchId { get; private set; }

    public Guid VariantId { get; private set; }

    public MovementType Type { get; private set; }

    /// <summary>Signed: positive adds stock, negative removes it.</summary>
    public decimal Quantity { get; private set; }

    public decimal UnitCost { get; private set; }

    public decimal BalanceAfter { get; private set; }

    public string? SourceType { get; private set; }

    public Guid? SourceId { get; private set; }

    public string? ReasonCode { get; private set; }

    public string? Note { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public bool OfflineOrigin { get; private set; }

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
