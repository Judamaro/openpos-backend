// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Application.Abstractions.Jobs;

/// <summary>When a job runs: a fixed interval or a cron expression (5 fields, UTC).</summary>
public sealed record JobSchedule
{
    private JobSchedule()
    {
    }

    /// <summary>Gets the fixed interval, or null for a cron schedule.</summary>
    public TimeSpan? Interval { get; private init; }

    /// <summary>Gets the cron expression (5 fields, UTC), or null for an interval schedule.</summary>
    public string? CronExpression { get; private init; }

    /// <summary>Creates a schedule that runs at a fixed interval.</summary>
    /// <param name="interval">Positive interval.</param>
    /// <returns>The schedule.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="interval"/> is not positive.</exception>
    public static JobSchedule Every(TimeSpan interval) =>
        interval > TimeSpan.Zero ? new JobSchedule { Interval = interval } : throw new ArgumentOutOfRangeException(nameof(interval));

    /// <summary>Creates a schedule from a cron expression.</summary>
    /// <param name="expression">Cron expression (5 fields, UTC).</param>
    /// <returns>The schedule.</returns>
    /// <exception cref="ArgumentException"><paramref name="expression"/> is empty.</exception>
    public static JobSchedule Cron(string expression) =>
        string.IsNullOrWhiteSpace(expression) ? throw new ArgumentException("cron expression required", nameof(expression)) : new JobSchedule { CronExpression = expression };
}

/// <summary>Recurring background job executed by the worker (at most one replica runs it at a time).</summary>
public interface IScheduledJob
{
    /// <summary>Gets the unique job name.</summary>
    string Name { get; }

    /// <summary>Gets when the job runs.</summary>
    JobSchedule Schedule { get; }

    /// <summary>Runs the job once.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the run finishes.</returns>
    Task ExecuteAsync(CancellationToken cancellationToken);
}
