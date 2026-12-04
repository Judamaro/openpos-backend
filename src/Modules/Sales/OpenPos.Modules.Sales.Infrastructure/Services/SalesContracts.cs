// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Services;

/// <summary>
/// The real <see cref="ISalesSessionProbe"/> (replaces the null object of Cash): the DRAFT and PARKED sales of a session block its closing
/// (CAJ-02 RN-3), and so do the payments still PENDING (always none in the MVP, where every payment is captured, but the count is real).
/// </summary>
/// <param name="session">The session.</param>
internal sealed class SalesSessionProbe(IDbSession session) : ISalesSessionProbe
{
    public async Task<BlockingSales> GetBlockingSalesAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        var ids = await session.QueryAsync<Guid>(
            "SELECT id FROM sales.sales WHERE cash_session_id = @sessionId AND status IN ('DRAFT', 'PARKED') ORDER BY created_at, id",
            new { sessionId },
            cancellationToken);
        var pending = await session.ExecuteScalarAsync<long>(
            "SELECT count(*) FROM sales.payments WHERE cash_session_id = @sessionId AND status = 'PENDING'",
            new { sessionId },
            cancellationToken);
        return new BlockingSales([.. ids], (int)pending);
    }
}

/// <summary>Maps the unique-index race of a client-chosen sale id to the error the handler returns sequentially.</summary>
internal sealed class SalesUniqueViolationMapper : IExceptionMapper
{
    public Error? Map(Exception exception)
    {
        if (exception is not DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg })
        {
            return null;
        }

        return pg.ConstraintName switch
        {
            "pk_sales" => SaleErrors.IdTaken(),
            "ix_coupons_code" => SaleErrors.CouponCodeTaken(),
            "pk_payments" => Error.Validation("payments", "a payment id is already in use", "id_taken"),
            _ => null,
        };
    }
}
