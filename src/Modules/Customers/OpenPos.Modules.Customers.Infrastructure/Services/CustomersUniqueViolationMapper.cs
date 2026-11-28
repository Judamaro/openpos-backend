// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Services;

/// <summary>Maps the unique-index races (two simultaneous creations that slipped past the advisory locks) to CUSTOMER_DUPLICATE.</summary>
internal sealed class CustomersUniqueViolationMapper : IExceptionMapper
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
            "ix_customers_document_type_document_number" => CustomerErrors.DuplicateOnWrite("document"),
            "ix_customers_phone_e164" => CustomerErrors.DuplicateOnWrite("phone"),
            "ix_customers_email_lower" => CustomerErrors.DuplicateOnWrite("email"),
            "pk_customers" => CustomerErrors.IdTaken(),
            _ => null,
        };
    }
}
