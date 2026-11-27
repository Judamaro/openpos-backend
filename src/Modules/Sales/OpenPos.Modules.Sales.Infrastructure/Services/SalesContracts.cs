// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Services;

/// <summary>
/// The real <see cref="ISalesSessionProbe"/> (replaces the null object of Cash): the DRAFT and PARKED sales of a session block its closing
/// (CAJ-02 RN-3). Payments are recorded already captured in the MVP, so none is ever PENDING.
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
        return new BlockingSales([.. ids], 0);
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
            _ => null,
        };
    }
}
