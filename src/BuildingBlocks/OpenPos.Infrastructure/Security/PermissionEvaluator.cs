// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Security;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Infrastructure.Security;

/// <summary>Evaluates permissions against <see cref="ICurrentActor.Permissions"/> and, when missing, a valid override grant.</summary>
internal sealed class PermissionEvaluator(ICurrentActor actor, ISensitivePermissionCatalog sensitive, IOverrideTokenConsumer? consumer = null) : IPermissionEvaluator
{
    public bool Has(string permission) => actor.IsAuthenticated && actor.Permissions.Contains(permission);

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

internal sealed class SensitivePermissionCatalog : ISensitivePermissionCatalog
{
    public bool IsSensitive(string permission) => PermissionCodes.IsSensitive(permission);
}

/// <summary>Actor used outside HTTP (worker jobs, CLI, migrations): unauthenticated service context without permissions.</summary>
internal sealed class BackgroundActor : ICurrentActor, IActorImpersonation
{
    private Guid? _userId;
    private string? _username;

    public bool IsAuthenticated => false;

    public Guid? UserId => _userId;

    public string? Username => _username ?? "system";

    public void ActAs(Guid userId, string? username)
    {
        _userId = userId;
        _username = username;
    }

    public Guid? BranchId => null;

    public Guid? TerminalId => null;

    public Guid? RegisterId => null;

    public Guid? SessionId => null;

    public IReadOnlySet<string> Permissions { get; } = new HashSet<string>();

    public RoleLimits RoleLimits => RoleLimits.Unlimited;

    public OverrideGrant? OverrideGrant => null;

    public string? OverrideToken => null;

    public void GrantOverride(OverrideGrant grant) =>
        throw new InvalidOperationException("Overrides exist only for authenticated HTTP requests.");

    public string? Ip => null;

    public string? UserAgent => null;

    public string? RequestId => null;

    public bool IsServiceAccount => true;
}

