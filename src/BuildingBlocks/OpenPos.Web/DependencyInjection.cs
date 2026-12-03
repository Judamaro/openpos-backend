// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web;

/// <summary>Composition helpers of the HTTP building block: service registration and middleware order.</summary>
public static class DependencyInjection
{
    /// <summary>Registers the HTTP building blocks: JSON conventions, problem factory, HTTP-bound current actor.</summary>
    /// <param name="services">The service collection to register into.</param>
    /// <returns>The same <paramref name="services"/> for chaining.</returns>
    public static IServiceCollection AddOpenPosWeb(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddOpenPosJson();

        // Binding failures (malformed JSON, bad parameters) throw so the exception middleware renders Problem Details.
        services.Configure<Microsoft.AspNetCore.Routing.RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
        services.AddSingleton<ErrorTitleProvider>();
        services.AddOptions<RateLimitOptions>().Configure<IConfiguration>((options, configuration) => configuration.GetSection(RateLimitOptions.Section).Bind(options));
        services.TryAddSingleton<IRateLimitStore, MemoryRateLimitStore>();
        services.AddSingleton<FixedWindowCounter>();
        services.AddSingleton<OpenPosProblemFactory>();
        services.RemoveAll<ICurrentActor>();
        services.AddScoped<ICurrentActor, HttpContextCurrentActor>();
        return services;
    }

    /// <summary>Middleware order of plan §4.7 that does not depend on routing: RequestId and exception handling.</summary>
    /// <param name="app">The application pipeline builder.</param>
    /// <returns>The same <paramref name="app"/> for chaining.</returns>
    public static IApplicationBuilder UseOpenPosPreRouting(this IApplicationBuilder app) =>
        app.UseMiddleware<RequestIdMiddleware>()
           .UseMiddleware<ExceptionHandlingMiddleware>();

    /// <summary>Adds the maintenance-mode gate: <c>503 MAINTENANCE_MODE</c> for everything except the health checks while a restore runs (SEG-02 RN-5).</summary>
    /// <param name="app">The application pipeline builder.</param>
    /// <returns>The same <paramref name="app"/> for chaining.</returns>
    public static IApplicationBuilder UseOpenPosMaintenanceMode(this IApplicationBuilder app) =>
        app.UseMiddleware<MaintenanceModeMiddleware>();

    /// <summary>Adds the rate limiter (API-01 RN-3) and the <c>Deprecation</c> header plumbing. Call after authentication and routing.</summary>
    /// <param name="app">The application pipeline builder.</param>
    /// <returns>The same <paramref name="app"/> for chaining.</returns>
    public static IApplicationBuilder UseOpenPosRateLimiting(this IApplicationBuilder app) =>
        app.UseMiddleware<RateLimitMiddleware>()
           .UseMiddleware<DeprecationMiddleware>();

    /// <summary>Adds the first-run setup gate, which answers <c>423 SETUP_REQUIRED</c> until setup is completed (CFG-01 RN-5).</summary>
    /// <param name="app">The application pipeline builder.</param>
    /// <returns>The same <paramref name="app"/> for chaining.</returns>
    public static IApplicationBuilder UseOpenPosSetupGate(this IApplicationBuilder app) =>
        app.UseMiddleware<SetupGateMiddleware>();

    /// <summary>Token staleness check followed by central permission authorization. Call after routing and authentication.</summary>
    /// <param name="app">The application pipeline builder.</param>
    /// <returns>The same <paramref name="app"/> for chaining.</returns>
    public static IApplicationBuilder UseOpenPosAuthorization(this IApplicationBuilder app) =>
        app.UseMiddleware<TokenStaleMiddleware>()
           .UseMiddleware<ActorContextMiddleware>()
           .UseMiddleware<PermissionAuthorizationMiddleware>();
}
