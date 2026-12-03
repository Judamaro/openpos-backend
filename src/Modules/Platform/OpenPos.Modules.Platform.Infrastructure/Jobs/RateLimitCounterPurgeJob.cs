// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Jobs;

/// <summary>Deletes the counters of rate limit windows that ended more than an hour ago.</summary>
/// <param name="session">The database session used to delete the rows.</param>
/// <param name="logger">The logger that reports the purge.</param>
internal sealed class RateLimitCounterPurgeJob(IDbSession session, ILogger<RateLimitCounterPurgeJob> logger) : IScheduledJob
{
    /// <inheritdoc />
    public string Name => "platform.rate-limit-purge";

    /// <inheritdoc />
    public JobSchedule Schedule => JobSchedule.Cron("*/10 * * * *");

    /// <inheritdoc />
    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        var deleted = await session.ExecuteAsync("DELETE FROM platform.rate_limit_counters WHERE window_start < now() - interval '1 hour'", cancellationToken: cancellationToken);
        if (deleted > 0)
        {
            logger.LogInformation("Purged {Count} expired rate limit counter(s)", deleted);
        }
    }
}
