// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Security;

/// <summary>Fluent helpers that declare the access policy of an endpoint. Every endpoint must declare exactly one of them.</summary>
public static class EndpointAccessExtensions
{
    /// <summary>Requires a permission, evaluated centrally by <c>PermissionAuthorizationMiddleware</c>.</summary>
    /// <typeparam name="TBuilder">The endpoint convention builder type.</typeparam>
    /// <param name="builder">The endpoint builder.</param>
    /// <param name="permission">The required permission code.</param>
    /// <returns>The same <paramref name="builder"/> for chaining.</returns>
    /// <exception cref="ArgumentException"><paramref name="permission"/> is null, empty or whitespace.</exception>
    public static TBuilder RequirePermission<TBuilder>(this TBuilder builder, string permission)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);
        return builder.WithMetadata(new PermissionRequirementMetadata(permission));
    }

    /// <summary>Requires any authenticated user.</summary>
    /// <typeparam name="TBuilder">The endpoint convention builder type.</typeparam>
    /// <param name="builder">The endpoint builder.</param>
    /// <returns>The same <paramref name="builder"/> for chaining.</returns>
    public static TBuilder RequireAuthenticatedUser<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new AuthenticatedUserMetadata());

    /// <summary>Marks the endpoint as public. Public endpoints are rate limited per IP (120/min) unless <paramref name="rateLimited"/> is false (health checks).</summary>
    /// <typeparam name="TBuilder">The endpoint convention builder type.</typeparam>
    /// <param name="builder">The endpoint builder.</param>
    /// <param name="rateLimited">Whether to apply the public rate limit.</param>
    /// <returns>The same <paramref name="builder"/> for chaining.</returns>
    public static TBuilder AllowAnonymousPublic<TBuilder>(this TBuilder builder, bool rateLimited = true)
        where TBuilder : IEndpointConventionBuilder
    {
        builder.WithMetadata(new AnonymousPublicMetadata(), new AllowAnonymousAttribute());
        return rateLimited ? builder.RequireRateLimiting(RateLimitPolicies.Public) : builder;
    }

    /// <summary>Documents that the endpoint accepts the <c>Idempotency-Key</c> header.</summary>
    /// <typeparam name="TBuilder">The endpoint convention builder type.</typeparam>
    /// <param name="builder">The endpoint builder.</param>
    /// <returns>The same <paramref name="builder"/> for chaining.</returns>
    public static TBuilder WithIdempotencyKey<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new IdempotentEndpointMetadata());

    /// <summary>Documents that the endpoint requires <c>If-Match</c>.</summary>
    /// <typeparam name="TBuilder">The endpoint convention builder type.</typeparam>
    /// <param name="builder">The endpoint builder.</param>
    /// <returns>The same <paramref name="builder"/> for chaining.</returns>
    public static TBuilder WithIfMatch<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new RequiresIfMatchMetadata());

    /// <summary>True when the endpoint declares one of the three access policies (checked by architecture tests).</summary>
    /// <param name="metadata">The endpoint metadata.</param>
    /// <returns><see langword="true"/> when a permission, authenticated-user or anonymous-public policy is present.</returns>
    public static bool HasAccessPolicy(this EndpointMetadataCollection metadata) =>
        metadata.GetMetadata<PermissionRequirementMetadata>() is not null
        || metadata.GetMetadata<AuthenticatedUserMetadata>() is not null
        || metadata.GetMetadata<AnonymousPublicMetadata>() is not null;
}
