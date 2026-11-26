// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using OpenPos.Application.Abstractions.Security;

namespace OpenPos.Web.Security;

/// <summary>
/// <see cref="ICurrentActor"/> built from the authenticated <see cref="ClaimsPrincipal"/> (identity, branch, terminal, session)
/// and from the <see cref="ResolvedActor"/> that <see cref="ActorContextMiddleware"/> loaded from the database
/// (permissions and role limits). The access token never carries the permission list (spec CFG-03 RN-6).
/// </summary>
public sealed class HttpContextCurrentActor(IHttpContextAccessor accessor) : ICurrentActor
{
    public const string OverrideGrantItemKey = "openpos.override_grant";
    public const string ResolvedActorItemKey = "openpos.resolved_actor";
    public const string OverrideHeader = "X-Override-Token";

    private HttpContext? Http => accessor.HttpContext;

    private ClaimsPrincipal? User => Http?.User;

    private ResolvedActor? Resolved => Http?.Items.TryGetValue(ResolvedActorItemKey, out var value) == true ? value as ResolvedActor : null;

    public bool IsAuthenticated => User?.Identity?.IsAuthenticated == true;

    public Guid? UserId => GuidClaim(OpenPosClaims.Subject);

    public string? Username => Resolved?.Username;

    public Guid? BranchId => GuidClaim(OpenPosClaims.BranchId);

    public Guid? TerminalId => GuidClaim(OpenPosClaims.TerminalId);

    public Guid? RegisterId => GuidClaim(OpenPosClaims.RegisterId);

    public Guid? SessionId => GuidClaim(OpenPosClaims.SessionId);

    public IReadOnlySet<string> Permissions => Resolved?.Permissions ?? EmptyPermissions;

    public RoleLimits RoleLimits => Resolved?.Limits ?? new RoleLimits(0m, 0m);

    public OverrideGrant? OverrideGrant => Http?.Items.TryGetValue(OverrideGrantItemKey, out var grant) == true ? grant as OverrideGrant : null;

    public string? OverrideToken => Http?.Request.Headers[OverrideHeader].ToString() is { Length: > 0 } token ? token : null;

    public string? Ip => Http?.Connection.RemoteIpAddress?.ToString();

    public string? UserAgent => Http?.Request.Headers.UserAgent.ToString() is { Length: > 0 } ua ? ua : null;

    public string? RequestId => Http?.TraceIdentifier;

    public bool IsServiceAccount => Resolved?.IsServiceAccount == true;

    private static IReadOnlySet<string> EmptyPermissions { get; } = new HashSet<string>(StringComparer.Ordinal);

    public void GrantOverride(OverrideGrant grant)
    {
        if (Http is null)
        {
            throw new InvalidOperationException("No HTTP request in scope.");
        }

        Http.Items[OverrideGrantItemKey] = grant;
    }

    private Guid? GuidClaim(string type) => Guid.TryParse(User?.FindFirstValue(type), out var id) ? id : null;
}
