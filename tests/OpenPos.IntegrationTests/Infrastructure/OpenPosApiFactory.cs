// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using OpenPos.Infrastructure;
using OpenPos.IntegrationTests.Probe;
using OpenPos.Web.Modules;

namespace OpenPos.IntegrationTests.Infrastructure;

/// <summary>The real API host wired to the test database, plus a probe module with endpoints, handlers and a DbContext for the tests.</summary>
public sealed class OpenPosApiFactory(string connectionString) : WebApplicationFactory<Program>
{
    public const string JwtSigningKey = "integration-tests-signing-key-0123456789abcdef";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", connectionString);
        builder.UseSetting("Jwt:SigningKey", JwtSigningKey);
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("Serilog:MinimumLevel:Default", "Warning");
        builder.UseSetting("Serilog:MinimumLevel:Override:OpenPos", "Warning");

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IModuleInstaller>(new ProbeModule());
            services.AddSingleton<CommandCounter>();
            services.AddSingleton<EventCollector>();
            services.AddHandlersFromAssembly(typeof(ProbeModule).Assembly);
            services.AddModuleDbContext<ProbeDbContext>(ProbeDbContext.SchemaName);
        });
    }
}
