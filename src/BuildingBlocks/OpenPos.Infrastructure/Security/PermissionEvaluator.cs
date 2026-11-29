// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Security;

/// <summary>Evaluates permissions against <see cref="ICurrentActor.Permissions"/> and, when missing, a valid override grant.</summary>
/// <param name="actor">The current actor whose permissions are evaluated.</param>
/// <param name="sensitive">Tells which permissions an override may grant.</param>
/// <param name="consumer">Redeems override tokens; absent in hosts without the Identity module.</param>
internal sealed class PermissionEvaluator(ICurrentActor actor, ISensitivePermissionCatalog sensitive, IOverrideTokenConsumer? consumer = null) : IPermissionEvaluator
{
    /// <inheritdoc />
    public bool Has(string permission) => actor.IsAuthenticated && actor.Permissions.Contains(permission);

    /// <inheritdoc />
    public Result<PermissionDecision> RequireOrOverride(string permission)
    {
        if (Has(permission))
        {
            return new PermissionDecision(ViaOverride: false, AuthorizedBy: null);
        }

        if (actor.OverrideGrant is { } grant && string.Equals(grant.Permission, permission, StringComparison.Ordinal))
        {
            return new PermissionDecision(ViaOverride: true, AuthorizedBy: grant.AuthorizedBy);
        }

        return Error.From(ErrorCodes.Forbidden, detail: permission);
    }

    /// <inheritdoc />
    public async Task<Result<PermissionDecision>> RequireOrOverrideAsync(string permission, CancellationToken cancellationToken = default)
    {
        var immediate = RequireOrOverride(permission);
        if (immediate.IsSuccess
            || consumer is null
            || !sensitive.IsSensitive(permission)
            || string.IsNullOrWhiteSpace(actor.OverrideToken)
            || !actor.IsAuthenticated)
        {
            return immediate;
        }

        var grant = await consumer.ConsumeAsync(actor.OverrideToken, permission, cancellationToken);
        if (grant.IsFailure)
        {
            return grant.Error;
        }

        actor.GrantOverride(grant.Value);
        return new PermissionDecision(ViaOverride: true, AuthorizedBy: grant.Value.AuthorizedBy);
    }
}
