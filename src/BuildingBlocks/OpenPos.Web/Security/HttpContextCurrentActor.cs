// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Web.Security;

/// <summary>
/// <see cref="ICurrentActor"/> built from the authenticated <see cref="ClaimsPrincipal"/> (identity, branch, terminal, session)
/// and from the <see cref="ResolvedActor"/> that <see cref="ActorContextMiddleware"/> loaded from the database
/// (permissions and role limits). The access token never carries the permission list (spec CFG-03 RN-6).
/// </summary>
/// <param name="accessor">Gives access to the current HTTP context.</param>
internal sealed class HttpContextCurrentActor(IHttpContextAccessor accessor) : ICurrentActor
{
    /// <summary>The <c>HttpContext.Items</c> key under which a granted supervisor override is stored.</summary>
    public const string OverrideGrantItemKey = "openpos.override_grant";

    /// <summary>The <c>HttpContext.Items</c> key under which <see cref="ActorContextMiddleware"/> stores the <see cref="ResolvedActor"/>.</summary>
    public const string ResolvedActorItemKey = "openpos.resolved_actor";

    /// <summary>Header that carries the supervisor override token.</summary>
    public const string OverrideHeader = "X-Override-Token";

    private HttpContext? Http => accessor.HttpContext;

    private ClaimsPrincipal? User => Http?.User;

    private ResolvedActor? Resolved => Http?.Items.TryGetValue(ResolvedActorItemKey, out var value) == true ? value as ResolvedActor : null;

    /// <inheritdoc />
    public bool IsAuthenticated => User?.Identity?.IsAuthenticated == true;

    /// <inheritdoc />
    public Guid? UserId => GuidClaim(OpenPosClaims.Subject);

    /// <inheritdoc />
    public string? Username => Resolved?.Username;

    /// <inheritdoc />
    public Guid? BranchId => GuidClaim(OpenPosClaims.BranchId);

    /// <inheritdoc />
    public Guid? TerminalId => GuidClaim(OpenPosClaims.TerminalId);

    /// <inheritdoc />
    public Guid? RegisterId => GuidClaim(OpenPosClaims.RegisterId);

    /// <inheritdoc />
    public Guid? SessionId => GuidClaim(OpenPosClaims.SessionId);

    /// <inheritdoc />
    public IReadOnlySet<string> Permissions => Resolved?.Permissions ?? EmptyPermissions;

    /// <inheritdoc />
    public RoleLimits RoleLimits => Resolved?.Limits ?? new RoleLimits(0m, 0m);

    /// <inheritdoc />
    public OverrideGrant? OverrideGrant => Http?.Items.TryGetValue(OverrideGrantItemKey, out var grant) == true ? grant as OverrideGrant : null;

    /// <inheritdoc />
    public string? OverrideToken => Http?.Request.Headers[OverrideHeader].ToString() is { Length: > 0 } token ? token : null;

    /// <inheritdoc />
    public string? Ip => Http?.Connection.RemoteIpAddress?.ToString();

    /// <inheritdoc />
    public string? UserAgent => Http?.Request.Headers.UserAgent.ToString() is { Length: > 0 } ua ? ua : null;

    /// <inheritdoc />
    public string? Route => Http is null
        ? null
        : $"{Http.Request.Method} {NormalizePath((Http.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? Http.Request.Path.Value)}";

    /// <inheritdoc />
    public string? RequestId => Http?.TraceIdentifier;

    /// <inheritdoc />
    public bool IsServiceAccount => Resolved?.IsServiceAccount == true;

    private static IReadOnlySet<string> EmptyPermissions { get; } = new HashSet<string>(StringComparer.Ordinal);

    /// <inheritdoc />
    public void GrantOverride(OverrideGrant grant)
    {
        if (Http is null)
        {
            throw new InvalidOperationException("No HTTP request in scope.");
        }

        Http.Items[OverrideGrantItemKey] = grant;
    }

    private static string NormalizePath(string? path) =>
        string.IsNullOrEmpty(path) ? "/" : System.Text.RegularExpressions.Regex.Replace(path.Length > 1 ? path.TrimEnd('/') : path, @"\{([^}:]+):[^}]+\}", "{$1}");

    private Guid? GuidClaim(string type) => Guid.TryParse(User?.FindFirstValue(type), out var id) ? id : null;
}
