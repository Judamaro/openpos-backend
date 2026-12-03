// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Infrastructure.Services;

/// <summary>Maps the unique-index races (two simultaneous reversals, a reused id) to the same errors the handlers return sequentially.</summary>
internal sealed class InventoryUniqueViolationMapper : IExceptionMapper
{
    /// <inheritdoc />
    public Error? Map(Exception exception)
    {
        if (exception is not DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg })
        {
            return null;
        }

        return pg.ConstraintName switch
        {
            "ix_stock_adjustments_reverses_id" => StockAdjustmentErrors.AlreadyReversed(),
            "pk_stock_adjustments" => StockAdjustmentErrors.IdTaken(),
            "ix_stock_counts_branch_in_progress" => StockCountErrors.AlreadyOpen(),
            "ix_stock_alerts_branch_id_variant_id" => StockAlertErrors.ActiveAlertExists(),
            _ => null,
        };
    }
}
