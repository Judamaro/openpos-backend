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

    string? Ip { get; }

    string? UserAgent { get; }

    string? RequestId { get; }

    bool IsServiceAccount { get; }
}
