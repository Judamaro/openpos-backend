// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using OpenPos.Application.Abstractions.Security;

namespace OpenPos.Web.Security;

/// <summary>
/// <see cref="ICurrentActor"/> built from the authenticated <see cref="ClaimsPrincipal"/>. Until the Identity module
/// (F1) resolves permissions from the database it reads one <c>perm</c> claim per permission.
/// </summary>
public sealed class HttpContextCurrentActor(IHttpContextAccessor accessor) : ICurrentActor
{
    public const string OverrideGrantItemKey = "openpos.override_grant";

    private IReadOnlySet<string>? _permissions;

    private HttpContext? Http => accessor.HttpContext;

    private ClaimsPrincipal? User => Http?.User;

    public bool IsAuthenticated => User?.Identity?.IsAuthenticated == true;

    public Guid? UserId => GuidClaim(OpenPosClaims.Subject);

    public string? Username => User?.FindFirstValue("username") ?? User?.FindFirstValue(OpenPosClaims.Subject);

    public Guid? BranchId => GuidClaim(OpenPosClaims.BranchId);

    public Guid? TerminalId => GuidClaim(OpenPosClaims.TerminalId);

    public Guid? RegisterId => GuidClaim(OpenPosClaims.RegisterId);

    public Guid? SessionId => GuidClaim(OpenPosClaims.SessionId);

    public IReadOnlySet<string> Permissions =>
        _permissions ??= User?.FindAll(OpenPosClaims.Permission).Select(c => c.Value).ToHashSet(StringComparer.Ordinal) ?? [];

    public RoleLimits RoleLimits => new(DecimalClaim("max_discount_percent"), DecimalClaim("max_void_amount"));

    public OverrideGrant? OverrideGrant => Http?.Items.TryGetValue(OverrideGrantItemKey, out var grant) == true ? grant as OverrideGrant : null;

    public string? Ip => Http?.Connection.RemoteIpAddress?.ToString();

    public string? UserAgent => Http?.Request.Headers.UserAgent.ToString() is { Length: > 0 } ua ? ua : null;

    public string? RequestId => Http?.TraceIdentifier;

    public bool IsServiceAccount => User?.FindFirstValue("service_account") == "true";

    private Guid? GuidClaim(string type) => Guid.TryParse(User?.FindFirstValue(type), out var id) ? id : null;

    private decimal? DecimalClaim(string type) =>
        decimal.TryParse(User?.FindFirstValue(type), NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : null;
}
