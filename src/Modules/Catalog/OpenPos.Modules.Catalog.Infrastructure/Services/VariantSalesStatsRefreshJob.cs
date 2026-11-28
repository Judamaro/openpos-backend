// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Services;

/// <summary>Daily: drops daily counters older than the window and recomputes <c>units_30d</c> for every variant, so variants that stopped selling decay to zero.</summary>
/// <param name="session">The database session.</param>
/// <param name="unitOfWork">The unit of work.</param>
/// <param name="clock">The clock.</param>
internal sealed class VariantSalesStatsRefreshJob(IDbSession session, IUnitOfWork unitOfWork, IClock clock) : IScheduledJob
{
    /// <inheritdoc />
    public string Name => "catalog.variant-sales-refresh";

    /// <inheritdoc />
    public JobSchedule Schedule => JobSchedule.Cron("10 0 * * *");

    /// <inheritdoc />
    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);
        await session.ExecuteAsync("DELETE FROM catalog.variant_daily_sales WHERE day <= @cutoff", new { cutoff = today.AddDays(-VariantSalesStatsProjector.WindowDays - 5) }, cancellationToken);
        await session.ExecuteAsync(
            """
            INSERT INTO catalog.variant_sales_stats (variant_id, units_30d, updated_at)
            SELECT variant_id, coalesce(sum(units) FILTER (WHERE day > @since), 0), now() FROM catalog.variant_daily_sales GROUP BY variant_id
            ON CONFLICT (variant_id) DO UPDATE SET units_30d = EXCLUDED.units_30d, updated_at = now()
            """,
            new { since = today.AddDays(-VariantSalesStatsProjector.WindowDays) },
            cancellationToken);
        await session.ExecuteAsync(
            "UPDATE catalog.variant_sales_stats SET units_30d = 0, updated_at = now() WHERE units_30d <> 0 AND variant_id NOT IN (SELECT variant_id FROM catalog.variant_daily_sales WHERE day > @since)",
            new { since = today.AddDays(-VariantSalesStatsProjector.WindowDays) },
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
