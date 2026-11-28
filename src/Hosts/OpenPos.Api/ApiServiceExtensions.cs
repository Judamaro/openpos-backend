// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Api;

/// <summary>Service registration of the API host: authentication, CORS, rate limiting and health checks.</summary>
internal static class ApiServiceExtensions
{
    /// <summary>Registers the API key / JWT authentication schemes behind a single selector scheme.</summary>
    /// <param name="services">The service collection to register into.</param>
    /// <returns>The same <paramref name="services"/> for chaining.</returns>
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

    /// <summary>Registers the default CORS policy from <c>Cors:AllowedOrigins</c>; no origin is allowed when the list is empty.</summary>
    /// <param name="services">The service collection to register into.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The same <paramref name="services"/> for chaining.</returns>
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
    /// <param name="services">The service collection to register into.</param>
    /// <param name="configuration">The application configuration.</param>
    /// <returns>The same <paramref name="services"/> for chaining.</returns>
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

    /// <summary>Registers the readiness health check.</summary>
    /// <param name="services">The service collection to register into.</param>
    /// <returns>The same <paramref name="services"/> for chaining.</returns>
    public static IServiceCollection AddOpenPosHealth(this IServiceCollection services)
    {
        services.AddHealthChecks().AddCheck<ReadinessHealthCheck>("database", tags: ["ready"]);
        return services;
    }
}
