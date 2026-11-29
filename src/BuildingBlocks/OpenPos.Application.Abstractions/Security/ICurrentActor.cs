// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Application.Abstractions.Security;

/// <summary>Numeric limits of the actor's roles (spec CFG-02 RN-7). A null limit means unlimited.</summary>
/// <param name="MaxDiscountPercent">Highest discount percentage the actor may apply without override.</param>
/// <param name="MaxVoidAmount">Highest sale amount the actor may void without override.</param>
public sealed record RoleLimits(decimal? MaxDiscountPercent, decimal? MaxVoidAmount)
{
    /// <summary>Gets limits with no restriction.</summary>
    public static RoleLimits Unlimited { get; } = new(null, null);
}

/// <summary>Supervisor authorization granted through <c>X-Override-Token</c> for exactly one permission.</summary>
/// <param name="AuthorizedBy">Supervisor that issued the token.</param>
/// <param name="Permission">Permission the grant is bound to.</param>
/// <param name="GrantedAt">Instant at which the token was consumed.</param>
/// <param name="Context">Optional free-form context of the override.</param>
/// <param name="AuthorizerLimits">The numeric limits of the supervisor (for example <c>max_void_amount</c>), or null when not resolved.</param>
public sealed record OverrideGrant(Guid AuthorizedBy, string Permission, DateTimeOffset GrantedAt, string? Context = null, RoleLimits? AuthorizerLimits = null);

/// <summary>The caller of the current request or job.</summary>
public interface ICurrentActor
{
    /// <summary>Gets a value indicating whether the caller is authenticated.</summary>
    bool IsAuthenticated { get; }

    /// <summary>Gets the user identifier, if any.</summary>
    Guid? UserId { get; }

    /// <summary>Gets the username, if any.</summary>
    string? Username { get; }

    /// <summary>Gets the branch the caller works in, if any.</summary>
    Guid? BranchId { get; }

    /// <summary>Gets the terminal the request comes from, if any.</summary>
    Guid? TerminalId { get; }

    /// <summary>Gets the cash register bound to the token, if any.</summary>
    Guid? RegisterId { get; }

    /// <summary>Gets the cash session bound to the token, if any.</summary>
    Guid? SessionId { get; }

    /// <summary>Gets the permission codes held by the caller.</summary>
    IReadOnlySet<string> Permissions { get; }

    /// <summary>Gets the numeric limits derived from the caller's roles.</summary>
    RoleLimits RoleLimits { get; }

    /// <summary>Gets the override consumed during this request, if any.</summary>
    OverrideGrant? OverrideGrant { get; }

    /// <summary>Raw <c>X-Override-Token</c> header of the request, if any (spec CFG-02 RN-6).</summary>
    string? OverrideToken { get; }

    /// <summary>Records that a supervisor override was consumed for this request; later audit entries carry <c>authorized_by</c>.</summary>
    /// <param name="grant">Grant that was consumed.</param>
    void GrantOverride(OverrideGrant grant);

    /// <summary>Gets the client IP address, if known.</summary>
    string? Ip { get; }

    /// <summary>Gets the client user agent, if known.</summary>
    string? UserAgent { get; }

    /// <summary>Gets the matched route of the current HTTP request as <c>METHOD /route/pattern</c>, or null outside HTTP.</summary>
    string? Route { get; }

    /// <summary>Gets the correlation identifier of the request.</summary>
    string? RequestId { get; }

    /// <summary>Gets a value indicating whether the caller is an API-key service account.</summary>
    bool IsServiceAccount { get; }
}

/// <summary>
/// Implemented by the actor of background jobs: lets a job act on behalf of the user who requested the work (an import job runs as
/// its uploader), so audit columns and audit entries carry that user. HTTP requests never implement it.
/// </summary>
public interface IActorImpersonation
{
    /// <summary>Makes the job act as the given user.</summary>
    /// <param name="userId">User on whose behalf the job runs.</param>
    /// <param name="username">Username of that user, if known.</param>
    void ActAs(Guid userId, string? username);
}
