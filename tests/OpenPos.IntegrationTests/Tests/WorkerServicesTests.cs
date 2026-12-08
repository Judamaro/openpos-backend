// SPDX-License-Identifier: AGPL-3.0-or-later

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

            Assert.Equal(new[] { "background" }, Events.Handled);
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
        Assert.False(runner.ExecuteTask!.IsFaulted);
        await runner.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Module_jobs_are_registered_and_run()
    {
        await WithScopeAsync(async sp =>
        {
            var jobs = sp.GetServices<IScheduledJob>().ToList();
            Assert.Equivalent(new[] { "platform.audit-chain-verification", "platform.audit-partitions", "platform.rate-limit-purge", "catalog.import-jobs", "sales.draft-purge" }, jobs.Select(job => job.Name));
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

        Assert.Equal(TimeSpan.FromMinutes(5), ScheduledJobRunner.NextDelay(JobSchedule.Every(TimeSpan.FromMinutes(5)), now));
        Assert.Equal(TimeSpan.FromHours(17), ScheduledJobRunner.NextDelay(JobSchedule.Cron("0 3 * * *"), now));
        Assert.Equal(TimeSpan.FromMinutes(15), ScheduledJobRunner.NextDelay(JobSchedule.Cron("*/15 * * * *"), now));
    }
}

/// <summary>The worker and CLI compose the same modules as the API but without authentication: the container must still validate.</summary>
public sealed class WorkerCompositionTests
{
    [Fact]
    public void The_service_composition_of_the_worker_and_cli_validates_on_build()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = "Host=localhost;Port=1;Database=x;Username=x;Password=x",
            ["Assets:Path"] = Path.GetTempPath(),
        });
        IModuleInstaller[] modules =
        [
            new OpenPos.Modules.Platform.Infrastructure.PlatformModuleInstaller(),
            new OpenPos.Modules.Organization.Infrastructure.OrganizationModuleInstaller(),
            new OpenPos.Modules.Identity.Infrastructure.IdentityModuleInstaller(),
            new OpenPos.Modules.Catalog.Infrastructure.CatalogModuleInstaller(),
            new OpenPos.Modules.Inventory.Infrastructure.InventoryModuleInstaller(),
            new OpenPos.Modules.Cash.Infrastructure.CashModuleInstaller(),
            new OpenPos.Modules.Customers.Infrastructure.CustomersModuleInstaller(),
            new OpenPos.Modules.Sales.Infrastructure.SalesModuleInstaller(),
            new OpenPos.Modules.Reporting.Infrastructure.ReportingModuleInstaller(),
            new OpenPos.Modules.Sync.Infrastructure.SyncModuleInstaller(),
        ];
        builder.Services.AddOpenPosInfrastructure(builder.Configuration);
        builder.Services.AddModules(builder.Configuration, modules);
        builder.Services.AddOpenPosBackgroundServices();
        builder.ConfigureContainer(new DefaultServiceProviderFactory(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true }));

        Assert.Null(Record.Exception(() => builder.Build().Dispose()));
    }
}
