// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Infrastructure.Services;

/// <summary>
/// Maps the unique-index races (two simultaneous openings, two reversals of one movement, a reused code) to the errors the handlers return sequentially, and
/// a write that lost the race against a change of the kind of its payment method.
/// </summary>
internal sealed class CashUniqueViolationMapper : IExceptionMapper
{
    public Error? Map(Exception exception)
    {
        if (exception is PaymentMethodKindChangedException)
        {
            return Error.From(ErrorCodes.InvalidState, detail: "A payment method changed its kind while the operation ran: try again");
        }

        if (exception is not DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg })
        {
            return null;
        }

        return pg.ConstraintName switch
        {
            "ix_cash_sessions_register_id" => Error.From(ErrorCodes.SessionAlreadyOpen, detail: "The register already has an open cash session"),
            "ix_cash_movements_reverses_id" => Error.From(ErrorCodes.InvalidState, detail: "The movement was already reversed"),
            "ix_payment_methods_code" => Error.From(ErrorCodes.CodeTaken, detail: "The code is already used by another payment method"),
            "pk_payment_methods" or "pk_cash_movements" or "pk_cash_sessions" => Error.Validation("id", "is already in use", "id_taken"),
            _ => null,
        };
    }
}
