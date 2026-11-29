// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Ledger;

/// <summary>The outcome of <see cref="StockLedgerEngine.PrepareAsync"/>: nothing is persisted yet, so the caller can still reject it (approval, rollback).</summary>
public sealed class StockPosting
{
    internal StockPosting(Guid branchId, bool offlineOrigin, IReadOnlyList<PlannedMovement> movements, Dictionary<Guid, StockAlert> activeAlerts)
    {
        BranchId = branchId;
        OfflineOrigin = offlineOrigin;
        Movements = movements;
        ActiveAlerts = activeAlerts;
    }

    /// <summary>Gets the branch whose stock changes.</summary>
    public Guid BranchId { get; }

    /// <summary>Gets a value indicating whether the posting comes from an offline sale.</summary>
    public bool OfflineOrigin { get; }

    /// <summary>Gets the movements applied in memory.</summary>
    public IReadOnlyList<PlannedMovement> Movements { get; }

    /// <summary>Gets Σ |quantity| × unit cost of every movement (the value compared with the approval threshold).</summary>
    public decimal TotalValue => Movements.Sum(planned => Math.Abs(planned.Applied.Quantity) * planned.Applied.UnitCost);

    internal Dictionary<Guid, StockAlert> ActiveAlerts { get; }
}
