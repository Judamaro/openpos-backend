// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Services;

/// <summary>
/// Bounds the pushes one instance processes at the same time. A push holds a connection for the advisory lock of its terminal and leases another one for each
/// operation, so unbounded pushes could take the whole Npgsql pool and starve the operations that would release the locks. The slot is taken before any
/// connection is leased; when none frees up within <c>Sync:PushQueueTimeoutSeconds</c> the push is answered <c>503 SYNC_BUSY</c>.
/// </summary>
/// <param name="options">The Sync options.</param>
internal sealed class PushGate(IOptions<SyncOptions> options)
{
    private readonly SemaphoreSlim _slots = new(Math.Max(1, options.Value.MaxConcurrentPushes));
    private readonly TimeSpan _wait = TimeSpan.FromSeconds(Math.Max(0, options.Value.PushQueueTimeoutSeconds));

    /// <summary>Gets how long a rejected terminal should wait before it sends again.</summary>
    public TimeSpan RetryAfter => TimeSpan.FromSeconds(Math.Max(1, options.Value.PushQueueTimeoutSeconds));

    /// <summary>Waits for a free slot.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The slot, to dispose when the push ends; null when none freed up in time.</returns>
    public async Task<IDisposable?> EnterAsync(CancellationToken cancellationToken) =>
        await _slots.WaitAsync(_wait, cancellationToken) ? new Slot(_slots) : null;

    private sealed class Slot(SemaphoreSlim slots) : IDisposable
    {
        private int _released;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _released, 1) == 0)
            {
                slots.Release();
            }
        }
    }
}

/// <summary>
/// <see cref="IPullWatermark"/>: asks <c>pg_stat_activity</c> for the oldest open transaction of this database (other than this connection), whether or not it
/// holds a transaction id yet: one that has not written may still write rows stamped before the sample. A long reader only holds the cursor back. The role of the
/// application sees the transaction start and id of the sessions of its own role, which are the ones that write the rows; a writer of another role would be
/// invisible, and only the safety lag covers it.
/// </summary>
/// <param name="session">The database session of the scope.</param>
/// <param name="clock">The clock.</param>
/// <param name="options">The Sync options.</param>
internal sealed class PullWatermark(IDbSession session, IClock clock, IOptions<SyncOptions> options) : IPullWatermark
{
    /// <inheritdoc />
    public async Task<DateTimeOffset> GetAsync(CancellationToken cancellationToken)
    {
        // The clock first: a transaction that starts while the query runs is not seen by it, so the cutoff must not move past the moment of the sample.
        var instant = clock.UtcNow;
        var oldestWriter = await session.ExecuteScalarAsync<DateTime?>(
            "SELECT min(xact_start) FROM pg_stat_activity WHERE xact_start IS NOT NULL AND datname = current_database() AND pid <> pg_backend_pid()",
            null,
            cancellationToken);
        if (oldestWriter is { } started)
        {
            var start = new DateTimeOffset(DateTime.SpecifyKind(started, DateTimeKind.Utc));
            instant = start < instant ? start : instant;
        }

        return instant - TimeSpan.FromSeconds(Math.Max(0, options.Value.PullSafetyLagSeconds));
    }
}
