// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Consumers;

/// <summary>
/// Keeps <c>variant_daily_sales</c> and the rolling 30-day sum <c>variant_sales_stats.units_30d</c> (CAT-04 RN-3) up to date. The daily counters are
/// added atomically and the sum is recomputed from them, so a retry or a concurrent delivery cannot drift it.
/// </summary>
/// <param name="session">The database session (the outbox delivery transaction).</param>
/// <param name="clock">The clock.</param>
internal sealed class VariantSalesStatsProjector(IDbSession session, IClock clock)
{
    /// <summary>Window of the rolling sum in days.</summary>
    public const int WindowDays = 30;

    /// <summary>Adds (or, with a negative sign, subtracts) the units of the lines on the day of the sale.</summary>
    /// <param name="day">The UTC day of the sale.</param>
    /// <param name="lines">Variant and quantity of each line.</param>
    /// <param name="sign">1 for a completed sale, -1 for a voided one.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the sums are updated.</returns>
    public async Task ApplyAsync(DateOnly day, IEnumerable<(Guid VariantId, decimal Quantity)> lines, int sign, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(clock.UtcNow.UtcDateTime);
        foreach (var line in lines.GroupBy(item => item.VariantId).Select(group => (VariantId: group.Key, Units: group.Sum(item => item.Quantity) * sign)))
        {
            await session.ExecuteAsync(
                """
                INSERT INTO catalog.variant_daily_sales AS daily (variant_id, day, units) VALUES (@VariantId, @day, @Units)
                ON CONFLICT (variant_id, day) DO UPDATE SET units = daily.units + @Units
                """,
                new { line.VariantId, day, line.Units },
                cancellationToken);
            await session.ExecuteAsync(
                """
                INSERT INTO catalog.variant_sales_stats (variant_id, units_30d, updated_at)
                SELECT @variantId, coalesce(sum(units), 0), now() FROM catalog.variant_daily_sales WHERE variant_id = @variantId AND day > @since
                ON CONFLICT (variant_id) DO UPDATE SET units_30d = EXCLUDED.units_30d, updated_at = now()
                """,
                new { variantId = line.VariantId, since = today.AddDays(-WindowDays) },
                cancellationToken);
        }
    }
}
