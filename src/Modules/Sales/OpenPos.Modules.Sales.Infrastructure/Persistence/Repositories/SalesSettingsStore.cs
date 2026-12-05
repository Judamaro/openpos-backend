// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Persistence.Repositories;

/// <summary>The single-row sales settings (PAG-03 RN-7): the row is created with the defaults on the first update.</summary>
/// <param name="db">The module DbContext.</param>
/// <param name="session">The shared database session.</param>
internal sealed class SalesSettingsStore(SalesDbContext db, IDbSession session) : ISalesSettingsStore
{
    public async Task<(SalesSettings Settings, bool Stored)> GetAsync(CancellationToken cancellationToken)
    {
        var row = await db.SalesSettings.AsNoTracking().SingleOrDefaultAsync(settings => settings.Id == 1, cancellationToken);
        return row is null ? (SalesSettings.Defaults(), false) : (row, true);
    }

    public async Task<SalesSettings> GetForUpdateAsync(CancellationToken cancellationToken)
    {
        await session.ExecuteAsync(
            """
            INSERT INTO sales.sales_settings (id, layaway_min_deposit_percent, layaway_days, created_at, updated_at, version)
            VALUES (1, 20, 30, now(), now(), 1)
            ON CONFLICT (id) DO NOTHING
            """,
            null,
            cancellationToken);
        return await db.SalesSettings.AsTracking().SingleAsync(settings => settings.Id == 1, cancellationToken);
    }

    public Task SaveAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
