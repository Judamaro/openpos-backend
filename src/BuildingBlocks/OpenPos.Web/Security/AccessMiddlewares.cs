// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Security;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;
using OpenPos.Web.Problems;

namespace OpenPos.Web.Security;

/// <summary>Hook for the Identity module: reports tokens whose <c>perm_version</c> is outdated (rendered as 401 TOKEN_STALE).</summary>
public interface ITokenFreshnessCheck
{
    Task<bool> IsStaleAsync(ClaimsPrincipal user, CancellationToken cancellationToken);
}

/// <summary>Permissions and limits of the authenticated actor, resolved from the database for the current request.</summary>
public sealed record ResolvedActor(
    string? Username,
    IReadOnlySet<string> Permissions,
    RoleLimits Limits,
    bool IsServiceAccount,
    bool MustChangePassword);

public enum ActorResolutionStatus
{
    Resolved,

    /// <summary>The token's <c>perm_version</c> is older than the user's (401 TOKEN_STALE).</summary>
    Stale,

    /// <summary>The user, session or API key no longer exists or was revoked (401 UNAUTHENTICATED).</summary>
    Invalid,
}

public sealed record ActorResolution(ActorResolutionStatus Status, ResolvedActor? Actor = null);

/// <summary>Implemented by the Identity module: loads effective permissions (cached by user, branch and perm_version) and checks token freshness.</summary>
public interface IActorAuthorizationResolver
{
    Task<ActorResolution> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken);
}

/// <summary>Authentication handlers that fail with a specific code (API_KEY_INVALID, ...) leave it here so the 401 carries it.</summary>
public static class AuthFailure
{
    public const string ItemKey = "openpos.auth_error";
}

/// <summary>Endpoints a user may call while <c>must_change_password</c> is pending.</summary>
public sealed record AllowPasswordChangePendingMetadata;

/// <summary>Loads the <see cref="ResolvedActor"/> of authenticated requests and rejects stale tokens and revoked sessions.</summary>
public sealed class ActorContextMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.User.Identity?.IsAuthenticated == true
            && context.RequestServices.GetService(typeof(IActorAuthorizationResolver)) is IActorAuthorizationResolver resolver)
        {
            var resolution = await resolver.ResolveAsync(context.User, context.RequestAborted);
            switch (resolution.Status)
            {
                case ActorResolutionStatus.Stale:
                    await ProblemResult.WriteAsync(context, Error.From(ErrorCodes.TokenStale));
                    return;
                case ActorResolutionStatus.Invalid:
                    await ProblemResult.WriteAsync(context, Error.From(ErrorCodes.Unauthenticated));
                    return;
            }

            var resolved = resolution.Actor!;
            context.Items[HttpContextCurrentActor.ResolvedActorItemKey] = resolved;
            if (resolved.MustChangePassword
                && context.GetEndpoint()?.Metadata.GetMetadata<AllowPasswordChangePendingMetadata>() is null
                && context.GetEndpoint()?.Metadata.GetMetadata<AnonymousPublicMetadata>() is null)
            {
                await ProblemResult.WriteAsync(context, Error.From(ErrorCodes.Forbidden, detail: "PASSWORD_CHANGE_REQUIRED"));
                return;
            }
        }

        await next(context);
    }
}

public sealed class TokenStaleMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, IEnumerable<ITokenFreshnessCheck> checks)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            foreach (var check in checks)
            {
                if (await check.IsStaleAsync(context.User, context.RequestAborted))
                {
                    await ProblemResult.WriteAsync(context, Error.From(ErrorCodes.TokenStale));
                    return;
                }
            }
        }

        await next(context);
    }
}

/// <summary>
/// Central permission enforcement (spec CFG-02): reads the access metadata of the matched endpoint. Endpoints
/// without any declared policy fail closed. A 403 on a sensitive permission is recorded in the audit trail.
/// </summary>
public sealed class PermissionAuthorizationMiddleware(RequestDelegate next, ILogger<PermissionAuthorizationMiddleware> logger)
{
    public async Task InvokeAsync(
        HttpContext context,
        ICurrentActor actor,
        IPermissionEvaluator permissions,
        ISensitivePermissionCatalog sensitive,
        IAuditLog audit)
    {
        var endpoint = context.GetEndpoint();
        if (endpoint is null || endpoint.Metadata.GetMetadata<AnonymousPublicMetadata>() is not null)
        {
            await next(context);
            return;
        }

        var requirement = endpoint.Metadata.GetMetadata<PermissionRequirementMetadata>();
        if (requirement is null && endpoint.Metadata.GetMetadata<AuthenticatedUserMetadata>() is null)
        {
            logger.LogError("Endpoint {Endpoint} declares no access policy; denying", endpoint.DisplayName);
            await ProblemResult.WriteAsync(context, Error.From(ErrorCodes.Forbidden, detail: "endpoint without access policy"));
            return;
        }

        if (!actor.IsAuthenticated)
        {
            var failure = context.Items.TryGetValue(AuthFailure.ItemKey, out var item) && item is Error authError
                ? authError
                : Error.From(ErrorCodes.Unauthenticated);
            await ProblemResult.WriteAsync(context, failure);
            return;
        }

        if (requirement is not null && !permissions.Has(requirement.Permission))
        {
            // A sensitive permission may be satisfied by a supervisor override (X-Override-Token, spec CFG-02 RN-5/6).
            var decision = await permissions.RequireOrOverrideAsync(requirement.Permission, context.RequestAborted);
            if (decision.IsFailure)
            {
                await RecordDeniedAsync(context, requirement.Permission, sensitive, audit, decision.Error.Code);
                await ProblemResult.WriteAsync(context, decision.Error.Code == ErrorCodes.Forbidden
                    ? Error.From(ErrorCodes.Forbidden, detail: requirement.Permission)
                    : decision.Error);
                return;
            }

            await RecordOverrideUsedAsync(context, requirement.Permission, decision.Value, audit);
        }

        await next(context);
    }

    private async Task RecordOverrideUsedAsync(HttpContext context, string permission, PermissionDecision decision, IAuditLog audit)
    {
        try
        {
            await audit.RecordAsync(
                new AuditEntry(
                    "security.override.used",
                    EntityType: "endpoint",
                    EntityId: $"{context.Request.Method} {context.Request.Path}",
                    After: new { permission },
                    AuthorizedBy: decision.AuthorizedBy),
                context.RequestAborted);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not audit the override used for {Permission}", permission);
        }
    }

    private async Task RecordDeniedAsync(HttpContext context, string permission, ISensitivePermissionCatalog sensitive, IAuditLog audit, string reason)
    {
        if (!sensitive.IsSensitive(permission))
        {
            return;
        }

        try
        {
            await audit.RecordAsync(
                new AuditEntry(
                    "security.permission.denied",
                    EntityType: "endpoint",
                    EntityId: $"{context.Request.Method} {context.Request.Path}",
                    After: new { permission, reason }),
                context.RequestAborted);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not audit the denied attempt on {Permission}", permission);
        }
    }
}
