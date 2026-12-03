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

    /// <summary>Requires a permission, or any of the alternative permissions (for example the download of an export that several permissions may produce).</summary>
    /// <typeparam name="TBuilder">The endpoint convention builder type.</typeparam>
    /// <param name="builder">The endpoint builder.</param>
    /// <param name="permission">The main permission code (documented as <c>x-permission</c>).</param>
    /// <param name="alternatives">Other permission codes that also grant access.</param>
    /// <returns>The same <paramref name="builder"/> for chaining.</returns>
    public static TBuilder RequireAnyPermission<TBuilder>(this TBuilder builder, string permission, params string[] alternatives)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permission);
        return builder.WithMetadata(new PermissionRequirementMetadata(permission, alternatives));
    }

    /// <summary>
    /// Documents permissions that the handler evaluates itself (through <c>IPermissionEvaluator.RequireOrOverrideAsync</c>), for example
    /// <c>sales.void</c> on a route that the middleware only guards with <c>sales.create</c>. Listed as <c>x-permission-conditional</c>.
    /// </summary>
    /// <typeparam name="TBuilder">The endpoint convention builder type.</typeparam>
    /// <param name="builder">The endpoint builder.</param>
    /// <param name="permissions">The permission codes the handler may require.</param>
    /// <returns>The same <paramref name="builder"/> for chaining.</returns>
    public static TBuilder RequiresHandlerPermission<TBuilder>(this TBuilder builder, params string[] permissions)
        where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(permissions);
        return builder.WithMetadata(new HandlerPermissionMetadata(permissions));
    }

    /// <summary>Marks the endpoint as deprecated: responses carry <c>Deprecation</c> (and <c>Sunset</c>) headers (API-01 RN-4).</summary>
    /// <typeparam name="TBuilder">The endpoint convention builder type.</typeparam>
    /// <param name="builder">The endpoint builder.</param>
    /// <param name="since">When the endpoint was deprecated.</param>
    /// <param name="sunset">When it will be removed, if known.</param>
    /// <returns>The same <paramref name="builder"/> for chaining.</returns>
    public static TBuilder Deprecated<TBuilder>(this TBuilder builder, DateTimeOffset since, DateTimeOffset? sunset = null)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new DeprecatedEndpointMetadata(since, sunset));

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

    /// <summary>Documents the error codes of Annex C that the endpoint can return besides the generic ones (the OpenAPI <c>x-error-codes</c> extension).</summary>
    /// <typeparam name="TBuilder">The endpoint convention builder type.</typeparam>
    /// <param name="builder">The endpoint builder.</param>
    /// <param name="codes">The error codes, see <see cref="ErrorCodes"/>.</param>
    /// <returns>The same <paramref name="builder"/> for chaining.</returns>
    public static TBuilder WithErrorCodes<TBuilder>(this TBuilder builder, params string[] codes)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new ErrorCodesMetadata(codes));

    /// <summary>Documents that the endpoint requires <c>If-Match</c>.</summary>
    /// <typeparam name="TBuilder">The endpoint convention builder type.</typeparam>
    /// <param name="builder">The endpoint builder.</param>
    /// <returns>The same <paramref name="builder"/> for chaining.</returns>
    public static TBuilder WithIfMatch<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new RequiresIfMatchMetadata());

    /// <summary>Documents the <c>sort</c> query parameter of a list endpoint: the OpenAPI parameter gets the description of its allowed fields.</summary>
    /// <typeparam name="TBuilder">The endpoint convention builder type.</typeparam>
    /// <param name="builder">The endpoint builder.</param>
    /// <param name="description">The text of the parameter, normally <c>SortDefinition.Description</c>.</param>
    /// <returns>The same <paramref name="builder"/> for chaining.</returns>
    public static TBuilder WithSort<TBuilder>(this TBuilder builder, string description)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new SortableEndpointMetadata(description));

    /// <summary>True when the endpoint declares one of the three access policies (checked by architecture tests).</summary>
    /// <param name="metadata">The endpoint metadata.</param>
    /// <returns><see langword="true"/> when a permission, authenticated-user or anonymous-public policy is present.</returns>
    public static bool HasAccessPolicy(this EndpointMetadataCollection metadata) =>
        metadata.GetMetadata<PermissionRequirementMetadata>() is not null
        || metadata.GetMetadata<AuthenticatedUserMetadata>() is not null
        || metadata.GetMetadata<AnonymousPublicMetadata>() is not null;
}
