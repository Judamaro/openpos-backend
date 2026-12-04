// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Infrastructure.Services;

/// <summary>Maps the unique-index races (two simultaneous creations of the same tax id or code, two preferred suppliers of one variant) to the errors the handlers return sequentially.</summary>
internal sealed class PurchasingUniqueViolationMapper : IExceptionMapper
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
            "ix_suppliers_tax_id_normalized" => SupplierErrors.Duplicate("tax_id"),
            "ix_suppliers_code" => SupplierErrors.Duplicate("code"),
            "ix_supplier_products_preferred_variant" => SupplierErrors.PreferredConflict(),
            _ => null,
        };
    }
}
