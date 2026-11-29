// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Backups;

/// <summary>Reports whether the installation has a recent successful backup (SEG-02 RN-6: more than 48 hours without one raises the dashboard alert).</summary>
/// <param name="session">The database session.</param>
/// <param name="clock">The clock.</param>
internal sealed class BackupHealthReader(IDbSession session, IClock clock) : IBackupHealthReader
{
    private static readonly TimeSpan OverdueAfter = TimeSpan.FromHours(48);

    /// <inheritdoc />
    public async Task<BackupHealth> GetAsync(CancellationToken cancellationToken = default)
    {
        var last = await session.QuerySingleOrDefaultAsync<DateTime?>(
            "SELECT max(finished_at) FROM platform.backups WHERE status IN ('COMPLETED', 'PRUNED')",
            null,
            cancellationToken);
        DateTimeOffset? lastSuccess = last is { } value ? new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc)) : null;
        return new BackupHealth(lastSuccess, lastSuccess is null || clock.UtcNow - lastSuccess.Value > OverdueAfter);
    }
}
