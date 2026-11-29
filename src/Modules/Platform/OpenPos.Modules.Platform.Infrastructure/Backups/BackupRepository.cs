// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Backups;

/// <summary>EF Core implementation of <see cref="IBackupRepository"/> over the platform context.</summary>
/// <param name="context">The platform context.</param>
/// <param name="clock">The clock.</param>
internal sealed class BackupRepository(PlatformDbContext context, IClock clock) : IBackupRepository
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<Backup>> ListAsync((DateTimeOffset StartedAt, Guid Id)? before, int limit, CancellationToken cancellationToken)
    {
        if (before is { } position)
        {
            var startedAt = position.StartedAt.UtcDateTime;
            var id = position.Id;
            return await context.Backups
                .FromSql($"SELECT * FROM platform.backups WHERE status <> 'PRUNED' AND (started_at, id) < ({startedAt}, {id}) ORDER BY started_at DESC, id DESC LIMIT {limit}")
                .AsNoTracking()
                .ToListAsync(cancellationToken);
        }

        return await context.Backups
            .AsNoTracking()
            .Where(backup => backup.Status != BackupStatus.Pruned)
            .OrderByDescending(backup => backup.StartedAt)
            .ThenByDescending(backup => backup.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public Task<Backup?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        context.Backups.AsNoTracking().FirstOrDefaultAsync(backup => backup.Id == id, cancellationToken);

    /// <inheritdoc />
    public async Task<BackupSettings> GetSettingsAsync(CancellationToken cancellationToken)
    {
        var settings = await context.BackupSettings.FirstOrDefaultAsync(row => row.Id == BackupSettings.SingletonId, cancellationToken);
        if (settings is not null)
        {
            return settings;
        }

        settings = BackupSettings.CreateDefault(clock.UtcNow);
        context.BackupSettings.Add(settings);
        await context.SaveChangesAsync(cancellationToken);
        return settings;
    }

    /// <inheritdoc />
    public Task SaveSettingsAsync(CancellationToken cancellationToken) => context.SaveChangesAsync(cancellationToken);
}
