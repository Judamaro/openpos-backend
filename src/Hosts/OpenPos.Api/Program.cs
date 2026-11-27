// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using OpenPos.Api;
using OpenPos.Api.Health;
using OpenPos.Infrastructure;
using OpenPos.Infrastructure.Logging;
using OpenPos.Infrastructure.Migrations;
using OpenPos.Modules.Cash.Infrastructure;
using OpenPos.Modules.Catalog.Infrastructure;
using OpenPos.Modules.Customers.Infrastructure;
using OpenPos.Modules.Identity.Infrastructure;
using OpenPos.Modules.Inventory.Infrastructure;
using OpenPos.Modules.Organization.Infrastructure;
using OpenPos.Modules.Platform.Infrastructure;
using OpenPos.Modules.Sales.Infrastructure;
using OpenPos.Web;
using OpenPos.Web.Modules;
using OpenPos.Web.OpenApi;
using OpenPos.Web.Security;
using Scalar.AspNetCore;

// Modules composed by this host. Adding a module = implement IModuleInstaller and list it here (and in Worker/Cli).
IModuleInstaller[] modules = [new PlatformModuleInstaller(), new OrganizationModuleInstaller(), new IdentityModuleInstaller(), new CatalogModuleInstaller(), new InventoryModuleInstaller(), new CashModuleInstaller(), new CustomersModuleInstaller(), new SalesModuleInstaller()];

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenPosLogging(builder.Configuration);
builder.Services.AddOpenPosInfrastructure(builder.Configuration);
builder.Services.AddOpenPosJwt(builder.Configuration);
builder.Services.AddOpenPosWeb();
builder.Services.AddModules(builder.Configuration, modules);
builder.Services.AddOpenPosOpenApi();
builder.Services.AddOpenPosAuthentication();
builder.Services.AddOpenPosCors(builder.Configuration);
builder.Services.AddOpenPosRateLimiting(builder.Configuration);
builder.Services.AddOpenPosHealth();

var app = builder.Build();

if (app.Configuration.GetValue("Database:MigrateOnStartup", true))
{
    await app.Services.GetRequiredService<MigrationRunner>().MigrateAsync(app.Lifetime.ApplicationStopping);
}

// Middleware order (plan 4.7): RequestId, exception handling, CORS, SetupGate, routing, authentication,
// token staleness, permission authorization, rate limiter, endpoints.
app.UseOpenPosPreRouting();
app.UseCors();
app.UseOpenPosSetupGate();
app.UseRouting();
app.UseAuthentication();
app.UseOpenPosAuthorization();
app.UseRateLimiter();

app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false, ResponseWriter = HealthResponseWriter.WriteAsync }).AllowAnonymousPublic(rateLimited: false);
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = check => check.Tags.Contains("ready"),
    ResponseWriter = HealthResponseWriter.WriteAsync,
    ResultStatusCodes =
    {
        [HealthStatus.Healthy] = StatusCodes.Status200OK,
        [HealthStatus.Degraded] = StatusCodes.Status200OK,
        [HealthStatus.Unhealthy] = StatusCodes.Status503ServiceUnavailable,
    },
}).AllowAnonymousPublic(rateLimited: false);

app.MapOpenApi(OpenApiSetup.DocumentPath).AllowAnonymousPublic();
app.MapScalarApiReference("/docs", options =>
{
    options.WithTitle("OpenPOS API");
    options.WithOpenApiRoutePattern(OpenApiSetup.DocumentPath);
}).AllowAnonymousPublic();

app.MapModuleEndpoints(modules);

// Installers registered directly in DI (integration tests use this to add probe endpoints).
app.MapModuleEndpoints(app.Services.GetServices<IModuleInstaller>());

await app.RunAsync();

/// <summary>Entry point type, public so integration tests can use <c>WebApplicationFactory&lt;Program&gt;</c>.</summary>
public partial class Program;
