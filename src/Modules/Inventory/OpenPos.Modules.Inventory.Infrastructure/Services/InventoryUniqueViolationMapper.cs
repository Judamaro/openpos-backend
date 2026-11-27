// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpenPos.Application.Abstractions.Errors;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Inventory.Infrastructure.Services;

/// <summary>Maps the unique-index races (two simultaneous reversals, a reused id) to the same errors the handlers return sequentially.</summary>
internal sealed class InventoryUniqueViolationMapper : IExceptionMapper
{
    public Error? Map(Exception exception)
    {
        if (exception is not DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg })
        {
            return null;
        }

        return pg.ConstraintName switch
        {
            "ix_stock_adjustments_reverses_id" => Error.From(ErrorCodes.InvalidState, detail: "The adjustment was already reversed"),
            "pk_stock_adjustments" => Error.Validation("id", "is already in use", "id_taken"),
            "ix_stock_alerts_branch_id_variant_id" => Error.From(ErrorCodes.InvalidState, detail: "An active alert already exists"),
            _ => null,
        };
    }
}
