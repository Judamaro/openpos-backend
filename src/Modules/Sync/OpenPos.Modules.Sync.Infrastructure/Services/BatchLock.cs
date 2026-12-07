// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Services;

/// <summary>
/// <see cref="IBatchLock"/> with a PostgreSQL session advisory lock on the connection of the request: the transactions of the operations run on connections
/// of their own, so the lock outlives all of them. If the process dies the connection closes and PostgreSQL drops the lock.
/// </summary>
/// <param name="session">The database session of the request.</param>
/// <param name="logger">The logger.</param>
internal sealed class BatchLock(IDbSession session, ILogger<BatchLock> logger) : IBatchLock
{
    private const string Lock = "SELECT pg_advisory_lock(hashtextextended(@key, 0))";
    private const string Unlock = "SELECT pg_advisory_unlock(hashtextextended(@key, 0))";

    /// <inheritdoc />
    public async Task<IAsyncDisposable> AcquireAsync(Guid terminalId, CancellationToken cancellationToken)
    {
        var key = $"sync:push:{terminalId:D}";
        await session.ExecuteAsync(Lock, new { key }, cancellationToken);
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
