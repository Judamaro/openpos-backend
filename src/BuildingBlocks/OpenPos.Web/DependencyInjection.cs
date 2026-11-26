// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OpenPos.Application.Abstractions.Security;
using OpenPos.Web.Http;
using OpenPos.Web.Json;
using OpenPos.Web.Problems;
using OpenPos.Web.Security;
using OpenPos.Web.SetupGate;

namespace OpenPos.Web;

public static class DependencyInjection
{
    /// <summary>Registers the HTTP building blocks: JSON conventions, problem factory, HTTP-bound current actor.</summary>
    public static IServiceCollection AddOpenPosWeb(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddOpenPosJson();
        // Binding failures (malformed JSON, bad parameters) throw so the exception middleware renders Problem Details.
        services.Configure<Microsoft.AspNetCore.Routing.RouteHandlerOptions>(o => o.ThrowOnBadRequest = true);
        services.AddSingleton<ErrorTitleProvider>();
        services.AddSingleton<OpenPosProblemFactory>();
        services.RemoveAll<ICurrentActor>();
        services.AddScoped<ICurrentActor, HttpContextCurrentActor>();
        return services;
    }

    /// <summary>Middleware order of plan §4.7 that does not depend on routing: RequestId, exception handling, setup gate.</summary>
    public static IApplicationBuilder UseOpenPosPreRouting(this IApplicationBuilder app) =>
        app.UseMiddleware<RequestIdMiddleware>()
           .UseMiddleware<ExceptionHandlingMiddleware>();

    public static IApplicationBuilder UseOpenPosSetupGate(this IApplicationBuilder app) =>
        app.UseMiddleware<SetupGateMiddleware>();

    /// <summary>Token staleness check followed by central permission authorization. Call after routing and authentication.</summary>
    public static IApplicationBuilder UseOpenPosAuthorization(this IApplicationBuilder app) =>
        app.UseMiddleware<TokenStaleMiddleware>()
           .UseMiddleware<ActorContextMiddleware>()
           .UseMiddleware<PermissionAuthorizationMiddleware>();
}
