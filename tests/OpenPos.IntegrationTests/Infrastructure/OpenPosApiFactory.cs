// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OpenPos.Infrastructure;
using OpenPos.IntegrationTests.Probe;
using OpenPos.Modules.Sales.Contracts;
using OpenPos.SharedKernel.Time;
using OpenPos.Web.Modules;

namespace OpenPos.IntegrationTests.Infrastructure;

/// <summary>The real API host wired to the test database, plus a probe module with endpoints, handlers and a DbContext for the tests.</summary>
public sealed class OpenPosApiFactory(string connectionString) : WebApplicationFactory<Program>
{
    /// <summary>Root of the filesystem asset store (logos) of the test host.</summary>
    public string AssetsPath { get; } = Path.Combine(Path.GetTempPath(), "openpos-tests-assets-" + Guid.NewGuid().ToString("N"));

    public const string JwtSigningKey = "integration-tests-signing-key-0123456789abcdef";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", connectionString);
        builder.UseSetting("Jwt:SigningKey", JwtSigningKey);
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("Assets:Path", AssetsPath);
        builder.UseSetting("RateLimiting:PublicPerMinute", "1000000");
        builder.UseSetting("Serilog:MinimumLevel:Default", "Warning");
        builder.UseSetting("Serilog:MinimumLevel:Override:OpenPos", "Warning");

        builder.ConfigureTestServices(services =>
        {
            // A clock tests can move forward (lockout windows, token lifetimes) without sleeping.
            services.RemoveAll<IClock>();
            services.AddSingleton<TestClock>();
            services.AddSingleton<IClock>(sp => sp.GetRequiredService<TestClock>());

            // Sales (F5) does not exist yet: tests script what it would report to Cash (open sales, tax lines, voids, sellers).
            services.AddSingleton<SalesStubs>();
            services.RemoveAll<ISalesSessionProbe>();
            services.RemoveAll<ISalesSessionSummaryQuery>();
            services.AddScoped<ISalesSessionProbe, StubSalesSessionProbe>();
            services.AddScoped<ISalesSessionSummaryQuery, StubSalesSessionSummaryQuery>();

            services.AddSingleton<IModuleInstaller>(new ProbeModule());
            services.AddSingleton<CommandCounter>();
            services.AddSingleton<EventCollector>();
            services.AddHandlersFromAssembly(typeof(ProbeModule).Assembly);
            services.AddModuleDbContext<ProbeDbContext>(ProbeDbContext.SchemaName);
        });
    }
}

/// <summary>The system clock plus an offset that tests advance (<see cref="Advance"/>); reset before every test.</summary>
public sealed class TestClock : IClock
{
    private long _offsetTicks;

    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow.AddTicks(Interlocked.Read(ref _offsetTicks));

    public void Advance(TimeSpan by) => Interlocked.Add(ref _offsetTicks, by.Ticks);

    public void Reset() => Interlocked.Exchange(ref _offsetTicks, 0);
}

/// <summary>What the stand-in for the Sales module reports to Cash; reset before every test.</summary>
public sealed class SalesStubs
{
    public System.Collections.Concurrent.ConcurrentDictionary<Guid, BlockingSales> Blocking { get; } = new();

    public System.Collections.Concurrent.ConcurrentDictionary<Guid, SalesSessionSummary> Summaries { get; } = new();

    public void Reset()
    {
        Blocking.Clear();
        Summaries.Clear();
    }
}

internal sealed class StubSalesSessionProbe(SalesStubs stubs) : ISalesSessionProbe
{
    public Task<BlockingSales> GetBlockingSalesAsync(Guid sessionId, CancellationToken cancellationToken = default) =>
        Task.FromResult(stubs.Blocking.GetValueOrDefault(sessionId, BlockingSales.None));
}

internal sealed class StubSalesSessionSummaryQuery(SalesStubs stubs) : ISalesSessionSummaryQuery
{
    public Task<SalesSessionSummary> GetAsync(Guid sessionId, CancellationToken cancellationToken = default) =>
        Task.FromResult(stubs.Summaries.GetValueOrDefault(sessionId, SalesSessionSummary.Empty));

    public Task<IReadOnlyDictionary<Guid, SalesSessionSummary>> GetManyAsync(IReadOnlyCollection<Guid> sessionIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<Guid, SalesSessionSummary>>(sessionIds.ToDictionary(id => id, id => stubs.Summaries.GetValueOrDefault(id, SalesSessionSummary.Empty)));
}
