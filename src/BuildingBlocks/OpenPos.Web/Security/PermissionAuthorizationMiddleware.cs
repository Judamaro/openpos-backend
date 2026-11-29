// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Security;

/// <summary>
/// Central permission enforcement (spec CFG-02): reads the access metadata of the matched endpoint. Endpoints
/// without any declared policy fail closed. Every 403 is recorded in the audit trail.
/// </summary>
/// <param name="next">The next middleware in the pipeline.</param>
/// <param name="logger">The logger.</param>
internal sealed class PermissionAuthorizationMiddleware(RequestDelegate next, ILogger<PermissionAuthorizationMiddleware> logger)
{
    /// <summary>Enforces the access policy of the matched endpoint.</summary>
    /// <param name="context">The HTTP context.</param>
    /// <param name="actor">The current actor.</param>
    /// <param name="permissions">Evaluates permissions and supervisor overrides.</param>
    /// <param name="audit">The audit log.</param>
    /// <param name="denials">Audits every denied attempt.</param>
    /// <returns>A task that completes when the request has been handled.</returns>
    public async Task InvokeAsync(
        HttpContext context,
        ICurrentActor actor,
        IPermissionEvaluator permissions,
        IAuditLog audit,
        IPermissionDenialAuditor denials)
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

        if (requirement is not null && !permissions.Has(requirement.Permission) && requirement.Alternatives?.Any(permissions.Has) != true)
        {
            // A sensitive permission may be satisfied by a supervisor override (X-Override-Token, spec CFG-02 RN-5/6).
            var decision = await permissions.RequireOrOverrideAsync(requirement.Permission, context.RequestAborted);
            if (decision.IsFailure)
            {
                var denial = decision.Error.Code == ErrorCodes.Forbidden
                    ? Error.From(ErrorCodes.Forbidden, detail: requirement.Permission)
                    : decision.Error;
                if (denial.Type == ErrorType.Forbidden)
                {
                    await denials.RecordAsync(denial, requirement.Permission, context.RequestAborted);
                }

                await ProblemResult.WriteAsync(context, denial);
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
}
