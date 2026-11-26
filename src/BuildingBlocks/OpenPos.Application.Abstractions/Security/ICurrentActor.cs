// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Application.Abstractions.Security;

/// <summary>Numeric limits of the actor's roles (spec CFG-02 RN-7). A null limit means unlimited.</summary>
public sealed record RoleLimits(decimal? MaxDiscountPercent, decimal? MaxVoidAmount)
{
    public static RoleLimits Unlimited { get; } = new(null, null);
}

/// <summary>Supervisor authorization granted through <c>X-Override-Token</c> for exactly one permission.</summary>
public sealed record OverrideGrant(Guid AuthorizedBy, string Permission, DateTimeOffset GrantedAt, string? Context = null);

/// <summary>The caller of the current request or job.</summary>
public interface ICurrentActor
{
    bool IsAuthenticated { get; }

    Guid? UserId { get; }

    string? Username { get; }

    Guid? BranchId { get; }

    Guid? TerminalId { get; }

    Guid? RegisterId { get; }

    Guid? SessionId { get; }

    IReadOnlySet<string> Permissions { get; }

    RoleLimits RoleLimits { get; }

    OverrideGrant? OverrideGrant { get; }

    /// <summary>Raw <c>X-Override-Token</c> header of the request, if any (spec CFG-02 RN-6).</summary>
    string? OverrideToken { get; }

    /// <summary>Records that a supervisor override was consumed for this request; later audit entries carry <c>authorized_by</c>.</summary>
    void GrantOverride(OverrideGrant grant);

    string? Ip { get; }

    string? UserAgent { get; }

    string? RequestId { get; }

    bool IsServiceAccount { get; }
}

/// <summary>
/// Implemented by the actor of background jobs: lets a job act on behalf of the user who requested the work (an import job runs as
/// its uploader), so audit columns and audit entries carry that user. HTTP requests never implement it.
/// </summary>
public interface IActorImpersonation
{
    void ActAs(Guid userId, string? username);
}
