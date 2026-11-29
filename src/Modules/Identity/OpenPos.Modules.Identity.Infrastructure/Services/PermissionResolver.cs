// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Services;

/// <summary>
/// Effective permissions of a user in a branch, loaded from the database (never from the token): the union of the permissions of the
/// roles assigned for that branch or for all branches. Role limits combine as the maximum; any role without a limit makes it unlimited.
/// It is also the web layer's actor resolver: checks token freshness (<c>perm_version</c>), revoked sessions and disabled users.
/// </summary>
/// <param name="session">The database session.</param>
/// <param name="cache">The cache of resolved permissions.</param>
internal sealed class PermissionResolver(IDbSession session, PermissionCache cache) : IPermissionResolver, IActorAuthorizationResolver
{
    /// <inheritdoc />
    public async Task<EffectivePermissions> ResolveAsync(Guid userId, Guid? branchId, int permVersion, CancellationToken cancellationToken)
    {
        var key = $"{userId:N}:{branchId?.ToString("N") ?? "-"}:{permVersion}";
        if (cache.TryGet(key, out var cached) && cached is not null)
        {
            return cached;
        }

        var codes = (await session.QueryAsync<string>(
            """
            SELECT DISTINCT rp.permission_code
              FROM identity.user_roles ur JOIN identity.role_permissions rp ON rp.role_id = ur.role_id
             WHERE ur.user_id = @userId AND (ur.branch_id IS NULL OR ur.branch_id = @branchId)
            """,
            new { userId, branchId },
            cancellationToken)).ToHashSet(StringComparer.Ordinal);

        var limits = (await session.QueryAsync<string>(
            """
            SELECT r.limits::text
              FROM identity.user_roles ur JOIN identity.roles r ON r.id = ur.role_id
             WHERE ur.user_id = @userId AND (ur.branch_id IS NULL OR ur.branch_id = @branchId)
            """,
            new { userId, branchId },
            cancellationToken)).Select(json => JsonSerializer.Deserialize<RoleLimitValues>(json) ?? RoleLimitValues.Unlimited).ToList();

        var resolved = new EffectivePermissions(codes, CombineLimits(limits));
        cache.Set(key, resolved);
        return resolved;
    }

    /// <inheritdoc />
    /// <summary>The combined numeric limits of a user in a branch (not cached: used when an override token is consumed, POS-06 RN-2).</summary>
    /// <param name="userId">The user.</param>
    /// <param name="branchId">The branch, or null for every branch.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The limits.</returns>
    public async Task<RoleLimits> ResolveLimitsAsync(Guid userId, Guid? branchId, CancellationToken cancellationToken)
    {
        var limits = (await session.QueryAsync<string>(
            """
            SELECT r.limits::text
              FROM identity.user_roles ur JOIN identity.roles r ON r.id = ur.role_id
             WHERE ur.user_id = @userId AND (ur.branch_id IS NULL OR ur.branch_id = @branchId)
            """,
            new { userId, branchId },
            cancellationToken)).Select(json => JsonSerializer.Deserialize<RoleLimitValues>(json) ?? RoleLimitValues.Unlimited).ToList();
        return CombineLimits(limits);
    }

    public async Task<ActorResolution> ResolveAsync(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(principal.FindFirstValue(OpenPosClaims.Subject), out var userId))
        {
            return new ActorResolution(ActorResolutionStatus.Invalid);
        }

        var isApiKey = principal.FindFirst(ApiKeyClaims.ApiKeyId) is not null;
        var sessionId = Guid.TryParse(principal.FindFirstValue(OpenPosClaims.SessionId), out var family) ? family : (Guid?)null;
        var branchId = Guid.TryParse(principal.FindFirstValue(OpenPosClaims.BranchId), out var branch) ? branch : (Guid?)null;

        var row = await session.QuerySingleOrDefaultAsync<UserRow>(
            """
            SELECT u.username, u.status, u.perm_version, u.must_change_password, u.is_service_account,
                   (@sessionId::uuid IS NOT NULL AND EXISTS (SELECT 1 FROM identity.auth_sessions s WHERE s.family_id = @sessionId AND s.revoked_at IS NOT NULL)) AS session_revoked
              FROM identity.users u
             WHERE u.id = @userId
            """,
            new { userId, sessionId = isApiKey ? null : sessionId },
            cancellationToken);
        if (row is null || row.Status == "DISABLED" || row.SessionRevoked)
        {
            return new ActorResolution(ActorResolutionStatus.Invalid);
        }

        if (!isApiKey && int.TryParse(principal.FindFirstValue(OpenPosClaims.PermVersion), out var tokenVersion) && tokenVersion != row.PermVersion)
        {
            return new ActorResolution(ActorResolutionStatus.Stale);
        }

        if (!isApiKey && principal.FindFirstValue(OpenPosClaims.PermVersion) is null)
        {
            return new ActorResolution(ActorResolutionStatus.Stale);
        }

        var effective = await ResolveAsync(userId, isApiKey ? null : branchId, row.PermVersion, cancellationToken);
        var permissions = effective.Permissions;
        if (isApiKey && principal.FindFirstValue(ApiKeyClaims.Scopes) is { Length: > 0 } scopes)
        {
            var allowed = scopes.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
            permissions = permissions.Where(allowed.Contains).ToHashSet(StringComparer.Ordinal);
        }

        return new ActorResolution(
            ActorResolutionStatus.Resolved,
            new ResolvedActor(row.Username, permissions, effective.Limits, row.IsServiceAccount, row.MustChangePassword));
    }

    private static RoleLimits CombineLimits(IReadOnlyList<RoleLimitValues> limits)
    {
        if (limits.Count == 0)
        {
            return new RoleLimits(0m, 0m);
        }

        return new RoleLimits(
            limits.Any(limit => limit.MaxDiscountPercent is null) ? null : limits.Max(limit => limit.MaxDiscountPercent),
            limits.Any(limit => limit.MaxVoidAmount is null) ? null : limits.Max(limit => limit.MaxVoidAmount));
    }

    private sealed class UserRow
    {
        public string Username { get; set; } = string.Empty;

        public string Status { get; set; } = string.Empty;

        public int PermVersion { get; set; }

        public bool MustChangePassword { get; set; }

        public bool IsServiceAccount { get; set; }

        public bool SessionRevoked { get; set; }
    }
}
