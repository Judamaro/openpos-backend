// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Application.Abstractions.Jobs;

/// <summary>When a job runs: a fixed interval or a cron expression (5 fields, UTC).</summary>
public sealed record JobSchedule
{
    private JobSchedule()
    {
    }

    public TimeSpan? Interval { get; private init; }

    public string? CronExpression { get; private init; }

    public static JobSchedule Every(TimeSpan interval) =>
        interval > TimeSpan.Zero ? new JobSchedule { Interval = interval } : throw new ArgumentOutOfRangeException(nameof(interval));

    public static JobSchedule Cron(string expression) =>
        string.IsNullOrWhiteSpace(expression) ? throw new ArgumentException("cron expression required", nameof(expression)) : new JobSchedule { CronExpression = expression };
}

/// <summary>Recurring background job executed by the worker (at most one replica runs it at a time).</summary>
public interface IScheduledJob
{
    string Name { get; }

    JobSchedule Schedule { get; }

    Task ExecuteAsync(CancellationToken cancellationToken);
}
