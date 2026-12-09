// SPDX-License-Identifier: AGPL-3.0-or-later

// Modules composed by this host. Adding a module = implement IModuleInstaller and list it here (and in Worker/Cli).
IModuleInstaller[] modules = [new PlatformModuleInstaller(), new OrganizationModuleInstaller(), new IdentityModuleInstaller(), new CatalogModuleInstaller(), new InventoryModuleInstaller(), new CashModuleInstaller(), new CustomersModuleInstaller(), new PurchasingModuleInstaller(), new SalesModuleInstaller(), new ReportingModuleInstaller(), new IntegrationsModuleInstaller(), new SyncModuleInstaller()];

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenPosLogging(builder.Configuration);
builder.Services.AddOpenPosInfrastructure(builder.Configuration);
builder.Services.AddOpenPosJwt(builder.Configuration);
builder.Services.AddOpenPosWeb();
builder.Services.AddModules(builder.Configuration, modules);
builder.Services.AddOpenPosOpenApi();
builder.Services.AddOpenPosAuthentication();
builder.Services.AddOpenPosCors(builder.Configuration);
builder.Services.AddOpenPosHealth();

var app = builder.Build();

if (app.Configuration.GetValue("Database:MigrateOnStartup", true))
{
    await app.Services.GetRequiredService<MigrationRunner>().MigrateAsync(app.Lifetime.ApplicationStopping);
}

// Middleware order (plan 4.7): RequestId, exception handling, CORS, maintenance mode, SetupGate, routing, authentication,
// token staleness, permission authorization, rate limiter (per API key and per IP), endpoints.
app.UseOpenPosPreRouting();
app.UseCors();
app.UseOpenPosMaintenanceMode();
app.UseOpenPosSetupGate();
app.UseRouting();
app.UseAuthentication();
app.UseOpenPosAuthorization();
app.UseOpenPosRateLimiting();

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

/// <summary>Entry point type of the API host. Kept public and partial so integration and architecture tests can use <c>WebApplicationFactory&lt;Program&gt;</c>.</summary>
public partial class Program;
