// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using OpenPos.Api.Health;
using OpenPos.Infrastructure.Security;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;
using OpenPos.Web.Problems;
using OpenPos.Web.Security;

namespace OpenPos.Api;

internal static class ApiServiceExtensions
{
    public static IServiceCollection AddOpenPosAuthentication(this IServiceCollection services)
    {
        // One default scheme that picks the handler per request: API keys (`Bearer pos_sk_...`, registered by the Identity module)
        // or the JWT bearer handler for everything else.
        services.AddAuthentication(OpenPosAuthSchemes.Selector)
            .AddPolicyScheme(OpenPosAuthSchemes.Selector, "API key or JWT", options =>
                options.ForwardDefaultSelector = context =>
                    context.Request.Headers.Authorization.ToString().StartsWith(OpenPosAuthSchemes.ApiKeyBearerPrefix, StringComparison.Ordinal)
                        ? OpenPosAuthSchemes.ApiKey
                        : JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<JwtTokenService>((options, jwt) =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = jwt.ValidationParameters;
            });
        return services;
    }

    public static IServiceCollection AddOpenPosCors(this IServiceCollection services, IConfiguration configuration)
    {
        var origins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        services.AddCors(options => options.AddDefaultPolicy(policy =>
        {
            if (origins.Length > 0)
            {
                policy.WithOrigins(origins)
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .WithExposedHeaders("ETag", "X-Request-Id", "Retry-After", "Content-Language");
            }
        }));
        return services;
    }

    /// <summary>Per-IP limiter for public endpoints (API-01 RN-3: 120/min). Rejections are Problem Details with <c>Retry-After</c>.</summary>
    public static IServiceCollection AddOpenPosRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var perMinute = configuration.GetValue("RateLimiting:PublicPerMinute", 120);
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(RateLimitPolicies.Public, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = perMinute,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        AutoReplenishment = true,
                    }));
            options.OnRejected = async (context, cancellationToken) =>
            {
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter = ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(System.Globalization.CultureInfo.InvariantCulture);
                }

                await ProblemResult.WriteAsync(context.HttpContext, Error.From(ErrorCodes.RateLimited));
            };
        });
        return services;
    }

    public static IServiceCollection AddOpenPosHealth(this IServiceCollection services)
    {
        services.AddHealthChecks().AddCheck<ReadinessHealthCheck>("database", tags: ["ready"]);
        return services;
    }
}
