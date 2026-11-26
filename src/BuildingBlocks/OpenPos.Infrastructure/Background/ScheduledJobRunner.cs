// SPDX-License-Identifier: AGPL-3.0-or-later
using Cronos;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using OpenPos.Application.Abstractions.Jobs;

namespace OpenPos.Infrastructure.Background;

/// <summary>
/// Runs every registered <see cref="IScheduledJob"/> on its schedule. A session-level advisory lock per job name
/// guarantees that only one worker replica executes a given job at a time.
/// </summary>
public sealed class ScheduledJobRunner(
    IServiceScopeFactory scopeFactory,
    NpgsqlDataSource dataSource,
    TimeProvider timeProvider,
    ILogger<ScheduledJobRunner> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        List<(string Name, JobSchedule Schedule)> jobs;
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            jobs = scope.ServiceProvider.GetServices<IScheduledJob>().Select(j => (j.Name, j.Schedule)).ToList();
        }

        logger.LogInformation("Scheduled job runner started with {Count} job(s)", jobs.Count);
        await Task.WhenAll(jobs.Select(j => RunLoopAsync(j.Name, j.Schedule, stoppingToken)));
    }

    internal static TimeSpan? NextDelay(JobSchedule schedule, DateTimeOffset now)
    {
        if (schedule.Interval is { } interval)
        {
            return interval;
        }

        var next = CronExpression.Parse(schedule.CronExpression!).GetNextOccurrence(now.UtcDateTime, TimeZoneInfo.Utc);
        return next is null ? null : next.Value - now.UtcDateTime;
    }

    private async Task RunLoopAsync(string name, JobSchedule schedule, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var delay = NextDelay(schedule, timeProvider.GetUtcNow());
            if (delay is null)
            {
                return;
            }

            try
            {
                await Task.Delay(delay.Value < TimeSpan.Zero ? TimeSpan.Zero : delay.Value, timeProvider, cancellationToken);
                await ExecuteOnceAsync(name, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Scheduled job {Job} failed", name);
            }
        }
    }

    private async Task ExecuteOnceAsync(string name, CancellationToken cancellationToken)
    {
        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var tryLock = new NpgsqlCommand("SELECT pg_try_advisory_lock(hashtextextended(@name, 0))", connection);
        tryLock.Parameters.AddWithValue("name", "openpos.job." + name);
        if (await tryLock.ExecuteScalarAsync(cancellationToken) is not true)
        {
            logger.LogDebug("Job {Job} is running on another replica; skipping", name);
            return;
        }

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var job = scope.ServiceProvider.GetServices<IScheduledJob>().First(j => j.Name == name);
            logger.LogInformation("Running scheduled job {Job}", name);
            await job.ExecuteAsync(cancellationToken);
        }
        finally
        {
            await using var unlock = new NpgsqlCommand("SELECT pg_advisory_unlock(hashtextextended(@name, 0))", connection);
            unlock.Parameters.AddWithValue("name", "openpos.job." + name);
            await unlock.ExecuteNonQueryAsync(CancellationToken.None);
        }
    }
}
