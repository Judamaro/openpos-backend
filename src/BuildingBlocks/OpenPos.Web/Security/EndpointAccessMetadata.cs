// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;

namespace OpenPos.Web.Security;

/// <summary>The endpoint requires this permission (spec CFG-02). Evaluated centrally; handlers never inspect roles.</summary>
public sealed record PermissionRequirementMetadata(string Permission);

/// <summary>The endpoint requires any authenticated user.</summary>
public sealed record AuthenticatedUserMetadata;

/// <summary>The endpoint is intentionally public.</summary>
public sealed record AnonymousPublicMetadata;

/// <summary>Documents that the endpoint accepts the <c>Idempotency-Key</c> header.</summary>
public sealed record IdempotentEndpointMetadata;

/// <summary>Documents that the endpoint requires <c>If-Match</c>.</summary>
public sealed record RequiresIfMatchMetadata;

public static class RateLimitPolicies
{
    public const string Public = "public";
}

public static class EndpointAccessExtensions
{
    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, string permission)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);
        return builder.WithMetadata(new PermissionRequirementMetadata(permission));
    }

    public static TBuilder RequireAuthenticatedUser<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new AuthenticatedUserMetadata());

    /// <summary>Marks the endpoint as public. Public endpoints are rate limited per IP (120/min) unless <paramref name="rateLimited"/> is false (health checks).</summary>
    public static TBuilder AllowAnonymousPublic<TBuilder>(this TBuilder builder, bool rateLimited = true)
        where TBuilder : IEndpointConventionBuilder
    {
        builder.WithMetadata(new AnonymousPublicMetadata(), new AllowAnonymousAttribute());
        return rateLimited ? builder.RequireRateLimiting(RateLimitPolicies.Public) : builder;
    }

    public static TBuilder WithIdempotencyKey<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new IdempotentEndpointMetadata());

    public static TBuilder WithIfMatch<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new RequiresIfMatchMetadata());

    /// <summary>True when the endpoint declares one of the three access policies (checked by architecture tests).</summary>
    public static bool HasAccessPolicy(this EndpointMetadataCollection metadata) =>
        metadata.GetMetadata<PermissionRequirementMetadata>() is not null
        || metadata.GetMetadata<AuthenticatedUserMetadata>() is not null
        || metadata.GetMetadata<AnonymousPublicMetadata>() is not null;
}

/// <summary>Authentication scheme names of the API host.</summary>
public static class OpenPosAuthSchemes
{
    /// <summary>Policy scheme that forwards to <see cref="ApiKey"/> or to the JWT bearer handler depending on the Authorization header.</summary>
    public const string Selector = "OpenPos";

    public const string ApiKey = "ApiKey";

    /// <summary>API keys are sent as <c>Authorization: Bearer pos_sk_&lt;id&gt;_&lt;secret&gt;</c>.</summary>
    public const string ApiKeyBearerPrefix = "Bearer pos_sk_";
}

public static class AllowPasswordChangePendingExtensions
{
    /// <summary>The endpoint stays usable while the user still has to change a reset password (change password, permissions, logout).</summary>
    public static TBuilder AllowWhilePasswordChangePending<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new AllowPasswordChangePendingMetadata());
}
