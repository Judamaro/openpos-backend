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
            await ProblemResult.WriteAsync(context, Error.From(ErrorCodes.Unauthenticated));
            return;
        }

        if (requirement is not null && !permissions.Has(requirement.Permission))
        {
            await RecordDeniedAsync(context, requirement.Permission, sensitive, audit);
            await ProblemResult.WriteAsync(context, Error.From(ErrorCodes.Forbidden, detail: requirement.Permission));
            return;
        }

        await next(context);
    }

    private async Task RecordDeniedAsync(HttpContext context, string permission, ISensitivePermissionCatalog sensitive, IAuditLog audit)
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
                    After: new { permission }),
                context.RequestAborted);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not audit the denied attempt on {Permission}", permission);
        }
    }
}
