// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;
using OpenPos.Application.Abstractions.Events;
using OpenPos.Application.Abstractions.Jobs;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Infrastructure.Background;
using OpenPos.Infrastructure.Options;
using OpenPos.IntegrationTests.Infrastructure;
using OpenPos.IntegrationTests.Probe;

namespace OpenPos.IntegrationTests.Tests;

/// <summary>The hosted services that run inside <c>OpenPos.Worker</c>, started here against the test database.</summary>
public sealed class WorkerServicesTests(OpenPosFixture fixture) : ApiTestBase(fixture)
{
    [Fact]
    public async Task The_outbox_dispatcher_service_delivers_events_in_the_background()
    {
        var options = Options.Create(new OutboxOptions { PollInterval = TimeSpan.FromMilliseconds(50) });
        using var service = new OutboxDispatcherService(
            Services.GetRequiredService<IOutboxProcessor>(), options, NullLogger<OutboxDispatcherService>.Instance);
        await service.StartAsync(CancellationToken.None);
        try
        {
            await WithScopeAsync(sp => sp.GetRequiredService<IDispatcher>().Send(new PublishAndAuditCommand("background", Fail: false)));

            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (Events.Handled.Count == 0 && DateTime.UtcNow < deadline)
            {
                await Task.Delay(50);
            }

            Events.Handled.ShouldBe(["background"]);
        }
        finally
        {
            await service.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task The_scheduled_job_runner_starts_with_the_registered_jobs_and_stops_cleanly()
    {
        using var runner = new ScheduledJobRunner(
            Services.GetRequiredService<IServiceScopeFactory>(),
            Services.GetRequiredService<NpgsqlDataSource>(),
            TimeProvider.System,
            NullLogger<ScheduledJobRunner>.Instance);

        await runner.StartAsync(CancellationToken.None);
        await Task.Delay(300);
        runner.ExecuteTask!.IsFaulted.ShouldBeFalse();
        await runner.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Platform_jobs_are_registered_and_run()
    {
        await WithScopeAsync(async sp =>
        {
            var jobs = sp.GetServices<IScheduledJob>().ToList();
            jobs.Select(j => j.Name).ShouldBe(["platform.audit-chain-verification", "platform.audit-partitions"], ignoreOrder: true);
            foreach (var job in jobs)
            {
                await job.ExecuteAsync(CancellationToken.None);
            }
        });
    }

    [Fact]
    public void Schedules_resolve_to_a_delay()
    {
        var now = new DateTimeOffset(2026, 11, 26, 10, 0, 0, TimeSpan.Zero);

        ScheduledJobRunner.NextDelay(JobSchedule.Every(TimeSpan.FromMinutes(5)), now).ShouldBe(TimeSpan.FromMinutes(5));
        ScheduledJobRunner.NextDelay(JobSchedule.Cron("0 3 * * *"), now).ShouldBe(TimeSpan.FromHours(17));
        ScheduledJobRunner.NextDelay(JobSchedule.Cron("*/15 * * * *"), now).ShouldBe(TimeSpan.FromMinutes(15));
    }
}
