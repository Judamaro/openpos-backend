// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Backups;

/// <summary>EF Core implementation of <see cref="IBackupRepository"/> over the platform context.</summary>
/// <param name="context">The platform context.</param>
/// <param name="clock">The clock.</param>
internal sealed class BackupRepository(PlatformDbContext context, IClock clock) : IBackupRepository
{
    /// <summary>The sorts of <c>GET /backups</c>: the start time, newest first by default.</summary>
    public static readonly SortDefinition<Backup> Sort = new(
        [new("started_at", "started_at", SortType.Timestamp, row => row.StartedAt)],
        new("id", "id", SortType.Guid, row => row.Id),
        "-started_at");

    /// <inheritdoc />
    public async Task<Result<CursorPage<Backup>>> ListAsync(string? sort, string? cursor, int limit, CancellationToken cancellationToken)
    {
        Result<SortPlan<Backup>> planned = Sort.Prepare(sort, cursor);
        if (planned.IsFailure)
        {
            return planned.Error;
        }

        var plan = planned.Value;
        var parameters = new List<NpgsqlParameter> { new("take", limit + 1) };
        parameters.AddRange(plan.Keyset.Parameters.Select(parameter => new NpgsqlParameter(parameter.Key, parameter.Value)));

        // The keyset and the order come from the whitelist of SortDefinition (never from the client text); the values are parameters.
        var sql = "SELECT * FROM platform.backups WHERE status <> 'PRUNED' AND " + plan.Keyset.Sql + " ORDER BY " + plan.OrderBy + " LIMIT @take";
        var rows = await context.Backups
            .FromSqlRaw(sql, [.. parameters])
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        var page = rows.Take(limit).ToList();
        return new CursorPage<Backup>(page, rows.Count > limit ? plan.EncodeCursor(page[^1]) : null);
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
