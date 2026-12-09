// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Services;

/// <summary>
/// <see cref="IBatchLock"/> with a PostgreSQL session advisory lock on the connection of the request: the transactions of the operations run on connections
/// of their own, so the lock outlives all of them. If the process dies the connection closes and PostgreSQL drops the lock. The wait is bounded: the lock is
/// tried with <c>pg_try_advisory_lock</c> every few hundred milliseconds until <c>Sync:BatchLockTimeoutSeconds</c> passes, so a waiting push cannot hold its
/// connection forever.
/// </summary>
/// <param name="session">The database session of the request.</param>
/// <param name="options">The Sync options.</param>
/// <param name="logger">The logger.</param>
internal sealed class BatchLock(IDbSession session, IOptions<SyncOptions> options, ILogger<BatchLock> logger) : IBatchLock
{
    private const string TryLock = "SELECT pg_try_advisory_lock(hashtextextended(@key, 0))";
    private const string Unlock = "SELECT pg_advisory_unlock(hashtextextended(@key, 0))";
    private static readonly TimeSpan PollEvery = TimeSpan.FromMilliseconds(200);

    /// <inheritdoc />
    public async Task<IAsyncDisposable?> AcquireAsync(Guid terminalId, CancellationToken cancellationToken)
    {
        var key = $"sync:push:{terminalId:D}";
        var timeout = TimeSpan.FromSeconds(Math.Max(0, options.Value.BatchLockTimeoutSeconds));
        var started = TimeProvider.System.GetTimestamp();
        while (await session.ExecuteScalarAsync<bool>(TryLock, new { key }, cancellationToken) != true)
        {
            if (TimeProvider.System.GetElapsedTime(started) >= timeout)
            {
                return null;
            }

            await Task.Delay(PollEvery, cancellationToken);
        }

        return new Held(session, key, logger);
    }

    private sealed class Held(IDbSession session, string key, ILogger logger) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            try
            {
                await session.ExecuteAsync(Unlock, new { key }, CancellationToken.None);
            }
            catch (Exception exception)
            {
                // Closing the connection releases the lock anyway.
                logger.LogWarning(exception, "The advisory lock {Key} could not be released explicitly", key);
            }
        }
    }
}
