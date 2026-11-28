// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Infrastructure.Services;

/// <summary>Dapper implementation of <see cref="ICashDashboardQuery"/>.</summary>
/// <param name="session">The database session.</param>
internal sealed class CashDashboardQuery(IDbSession session) : ICashDashboardQuery
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<OpenRegisterInfo>> GetOpenRegistersAsync(IReadOnlyCollection<Guid>? branchIds, CancellationToken cancellationToken = default)
    {
        var rows = await session.QueryAsync<OpenRow>(
            """
            SELECT register_id AS RegisterId, branch_id AS BranchId, id AS SessionId, opened_by AS OpenedBy, opened_at AS OpenedAt, status AS Status
              FROM cash.cash_sessions
             WHERE status IN ('OPEN', 'CLOSING') AND (@branchIds::uuid[] IS NULL OR branch_id = ANY(@branchIds))
             ORDER BY opened_at
            """,
            new { branchIds = branchIds?.ToArray() },
            cancellationToken);
        return [.. rows.Select(row => new OpenRegisterInfo(row.RegisterId, row.BranchId, row.SessionId, row.OpenedBy, new DateTimeOffset(DateTime.SpecifyKind(row.OpenedAt, DateTimeKind.Utc), TimeSpan.Zero), row.Status))];
    }

    /// <inheritdoc />
    public async Task<PeriodCashDifferences> GetDifferencesAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, IReadOnlyCollection<Guid>? branchIds, CancellationToken cancellationToken = default)
    {
        var row = await session.QuerySingleOrDefaultAsync<DifferenceRow>(
            """
            SELECT count(*)::int AS Sessions,
                   coalesce(sum(cash_difference) FILTER (WHERE cash_difference > 0), 0) AS Surplus,
                   coalesce(sum(cash_difference) FILTER (WHERE cash_difference < 0), 0) AS Shortage,
                   coalesce(sum(cash_difference), 0) AS Net,
                   (count(*) FILTER (WHERE abs(cash_difference) > closing_tolerance))::int AS OutOfTolerance
              FROM cash.cash_sessions
             WHERE status = 'CLOSED' AND closed_at >= @fromUtc AND closed_at < @toUtc
               AND (@branchIds::uuid[] IS NULL OR branch_id = ANY(@branchIds))
            """,
            new { fromUtc = fromUtc.UtcDateTime, toUtc = toUtc.UtcDateTime, branchIds = branchIds?.ToArray() },
            cancellationToken);
        return row is null ? PeriodCashDifferences.None : new PeriodCashDifferences(row.Sessions, row.Surplus, row.Shortage, row.Net, row.OutOfTolerance);
    }

    private sealed class OpenRow
    {
        public Guid RegisterId { get; set; }

        public Guid BranchId { get; set; }

        public Guid SessionId { get; set; }

        public Guid OpenedBy { get; set; }

        public DateTime OpenedAt { get; set; }

        public string Status { get; set; } = string.Empty;
    }

    private sealed class DifferenceRow
    {
        public int Sessions { get; set; }

        public decimal Surplus { get; set; }

        public decimal Shortage { get; set; }

        public decimal Net { get; set; }

        public int OutOfTolerance { get; set; }
    }
}
