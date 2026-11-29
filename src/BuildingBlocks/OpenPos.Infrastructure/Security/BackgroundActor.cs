// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Security;

/// <summary>Actor used outside HTTP (worker jobs, CLI, migrations): unauthenticated service context without permissions.</summary>
internal sealed class BackgroundActor : ICurrentActor, IActorImpersonation
{
    private Guid? _userId;
    private string? _username;

    /// <inheritdoc />
    public bool IsAuthenticated => false;

    /// <inheritdoc />
    public Guid? UserId => _userId;

    /// <inheritdoc />
    public string? Username => _username ?? "system";

    /// <inheritdoc />
    public void ActAs(Guid userId, string? username)
    {
        _userId = userId;
        _username = username;
    }

    /// <inheritdoc />
    public Guid? BranchId => null;

    /// <inheritdoc />
    public Guid? TerminalId => null;

    /// <inheritdoc />
    public Guid? RegisterId => null;

    /// <inheritdoc />
    public Guid? SessionId => null;

    /// <inheritdoc />
    public IReadOnlySet<string> Permissions { get; } = new HashSet<string>();

    /// <inheritdoc />
    public RoleLimits RoleLimits => RoleLimits.Unlimited;

    /// <inheritdoc />
    public OverrideGrant? OverrideGrant => null;

    /// <inheritdoc />
    public string? OverrideToken => null;

    /// <inheritdoc />
    public void GrantOverride(OverrideGrant grant) =>
        throw new InvalidOperationException("Overrides exist only for authenticated HTTP requests.");

    /// <inheritdoc />
    public string? Ip => null;

    /// <inheritdoc />
    public string? UserAgent => null;

    /// <inheritdoc />
    public string? Route => null;

    /// <inheritdoc />
    public string? RequestId => null;

    /// <inheritdoc />
    public bool IsServiceAccount => true;
}
