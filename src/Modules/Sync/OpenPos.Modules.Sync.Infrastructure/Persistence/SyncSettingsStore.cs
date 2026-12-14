// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Persistence;

/// <summary>EF Core implementation of <see cref="ISyncSettingsStore"/> and of the public <see cref="ISyncSettingsReader"/>.</summary>
/// <param name="db">The Sync context.</param>
/// <param name="session">The shared database session.</param>
internal sealed class SyncSettingsStore(SyncDbContext db, IDbSession session) : ISyncSettingsStore, ISyncSettingsReader
{
    /// <inheritdoc />
    public async Task<(SyncSettings Settings, bool Stored)> GetAsync(CancellationToken cancellationToken)
    {
        var row = await db.SyncSettings.AsNoTracking().SingleOrDefaultAsync(settings => settings.Id == 1, cancellationToken);
        return row is null ? (SyncSettings.Defaults(), false) : (row, true);
    }

    /// <inheritdoc />
    public async Task<SyncSettings> GetForUpdateAsync(CancellationToken cancellationToken)
    {
        await session.ExecuteAsync(
            """
            INSERT INTO sync.sync_settings (id, ticket_block_size, conflict_pii_retention_days, created_at, updated_at, version)
            VALUES (1, 200, 90, now(), now(), 1)
            ON CONFLICT (id) DO NOTHING
            """,
            null,
            cancellationToken);
        return await db.SyncSettings.AsTracking().SingleAsync(settings => settings.Id == 1, cancellationToken);
    }

    /// <inheritdoc />
    public Task MarkSalesSyncAppliedBackfilledAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        session.ExecuteAsync(
            """
            INSERT INTO sync.sync_settings (id, ticket_block_size, conflict_pii_retention_days, sales_sync_applied_backfilled_at, created_at, updated_at, version)
            VALUES (1, 200, 90, @now, now(), now(), 1)
            ON CONFLICT (id) DO UPDATE SET sales_sync_applied_backfilled_at = @now
            """,
            new { now },
            cancellationToken);

    /// <inheritdoc />
    public void SetExpectedVersion(SyncSettings settings, int expectedVersion) => db.SetExpectedVersion(settings, expectedVersion);

    /// <inheritdoc />
    public Task SaveAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<int> GetTicketBlockSizeAsync(CancellationToken cancellationToken = default) =>
        (await GetAsync(cancellationToken)).Settings.TicketBlockSize;
}
