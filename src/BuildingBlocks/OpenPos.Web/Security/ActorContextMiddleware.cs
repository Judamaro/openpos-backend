// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Security;

/// <summary>Loads the <see cref="ResolvedActor"/> of authenticated requests and rejects stale tokens and revoked sessions.</summary>
/// <param name="next">The next middleware in the pipeline.</param>
internal sealed class ActorContextMiddleware(RequestDelegate next)
{
    /// <summary>Resolves the actor of an authenticated request and short-circuits stale or revoked ones.</summary>
    /// <param name="context">The HTTP context.</param>
    /// <returns>A task that completes when the request has been handled.</returns>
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
