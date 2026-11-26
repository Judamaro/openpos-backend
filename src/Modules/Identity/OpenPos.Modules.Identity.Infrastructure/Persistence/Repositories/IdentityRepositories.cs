// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Modules.Identity.Application.Abstractions;
using OpenPos.Modules.Identity.Domain;

namespace OpenPos.Modules.Identity.Infrastructure.Persistence.Repositories;

internal sealed class IdentityUnitOfWork(IdentityDbContext db) : IIdentityUnitOfWork
{
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

internal sealed class UserRepository(IdentityDbContext db, IDbSession session) : IUserRepository
{
    public void Add(User user) => db.Users.Add(user);

    public Task<User?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Users.Include(u => u.Roles).SingleOrDefaultAsync(u => u.Id == id, cancellationToken);

    public Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken) =>
        db.Users.Include(u => u.Roles).SingleOrDefaultAsync(u => u.Username == username, cancellationToken);

    public Task<bool> UsernameExistsAsync(string username, CancellationToken cancellationToken) =>
        db.Users.AnyAsync(u => u.Username == username, cancellationToken);

    public Task<bool> EmailExistsAsync(string email, Guid? exceptUserId, CancellationToken cancellationToken) =>
        db.Users.AnyAsync(u => u.Email == email && u.Id != exceptUserId, cancellationToken);

    public async Task<IReadOnlyList<string>> GetOtherPinHashesInScopeAsync(Guid exceptUserId, IReadOnlyCollection<Guid?> branchIds, CancellationToken cancellationToken)
    {
        var allBranches = branchIds.Count == 0 || branchIds.Any(b => b is null);
        var branches = branchIds.Where(b => b is not null).Select(b => b!.Value).ToArray();
        var hashes = await session.QueryAsync<string>(
            """
            SELECT DISTINCT u.pin_hash
              FROM identity.users u
             WHERE u.id <> @exceptUserId AND u.pin_hash IS NOT NULL AND u.status <> 'DISABLED'
               AND (@allBranches OR EXISTS (SELECT 1 FROM identity.user_roles ur
                                             WHERE ur.user_id = u.id AND (ur.branch_id IS NULL OR ur.branch_id = ANY(@branches))))
            """,
            new { exceptUserId, allBranches, branches },
            cancellationToken);
        return hashes.ToList();
    }

    public Task<bool> AnyActiveAdminAsync(CancellationToken cancellationToken) =>
        session.QuerySingleOrDefaultAsync<bool>(
            """
            SELECT EXISTS (SELECT 1 FROM identity.users u JOIN identity.user_roles ur ON ur.user_id = u.id
                            WHERE ur.role_id = @adminRole AND u.status <> 'DISABLED' AND NOT u.is_service_account)
            """,
            new { adminRole = SystemRoles.AdminId },
            cancellationToken);
}

internal sealed class AdminGuard(IDbSession session) : IAdminGuard
{
    /// <summary>"OPOSADMN" as a bigint: key of the lock that serializes changes to administrators.</summary>
    private const long LockKey = 0x4F504F5341444D4E;

    public Task LockAsync(CancellationToken cancellationToken) =>
        session.ExecuteAsync("SELECT pg_advisory_xact_lock(@key)", new { key = LockKey }, cancellationToken);

    public async Task<int> CountOtherActiveAdminsAsync(Guid exceptUserId, CancellationToken cancellationToken) =>
        await session.QuerySingleOrDefaultAsync<int>(
            """
            SELECT count(DISTINCT u.id)::int
              FROM identity.users u JOIN identity.user_roles ur ON ur.user_id = u.id
             WHERE ur.role_id = @adminRole AND u.status <> 'DISABLED' AND NOT u.is_service_account AND u.id <> @exceptUserId
            """,
            new { adminRole = SystemRoles.AdminId, exceptUserId },
            cancellationToken);
}

internal sealed class RoleRepository(IdentityDbContext db, IDbSession session) : IRoleRepository
{
    public void Add(Role role) => db.Roles.Add(role);

    public void Remove(Role role) => db.Roles.Remove(role);

    public Task<Role?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Roles.Include(r => r.Permissions).SingleOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<Role?> GetByCodeAsync(string code, CancellationToken cancellationToken) =>
        db.Roles.Include(r => r.Permissions).SingleOrDefaultAsync(r => r.Code == code, cancellationToken);

    public async Task<IReadOnlyList<Role>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await db.Roles.Include(r => r.Permissions).Where(r => ids.Contains(r.Id)).ToListAsync(cancellationToken);

    public Task BumpPermVersionForRoleAsync(Guid roleId, CancellationToken cancellationToken) =>
        session.ExecuteAsync(
            "UPDATE identity.users SET perm_version = perm_version + 1 WHERE id IN (SELECT user_id FROM identity.user_roles WHERE role_id = @roleId)",
            new { roleId },
            cancellationToken);

    public async Task<IReadOnlyList<string>> GetUnknownPermissionCodesAsync(IReadOnlyCollection<string> codes, CancellationToken cancellationToken)
    {
        if (codes.Count == 0)
        {
            return [];
        }

        var known = (await session.QueryAsync<string>(
            "SELECT code FROM identity.permissions WHERE code = ANY(@codes)",
            new { codes = codes.Distinct().ToArray() },
            cancellationToken)).ToHashSet(StringComparer.Ordinal);
        return codes.Where(c => !known.Contains(c)).Distinct().Order().ToList();
    }
}

internal sealed class AuthSessionRepository(IdentityDbContext db, IDbSession session) : IAuthSessionRepository
{
    public void Add(AuthSession authSession) => db.AuthSessions.Add(authSession);

    public Task<AuthSession?> FindByRefreshHashAsync(string refreshHash, CancellationToken cancellationToken) =>
        db.AuthSessions.SingleOrDefaultAsync(s => s.RefreshHash == refreshHash, cancellationToken);

    public async Task<bool> TryMarkUsedAsync(Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await session.ExecuteAsync(
            "UPDATE identity.auth_sessions SET used_at = @now WHERE id = @sessionId AND used_at IS NULL AND revoked_at IS NULL",
            new { sessionId, now = now.UtcDateTime },
            cancellationToken) == 1;

    public Task<int> RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken) =>
        session.ExecuteAsync(
            "UPDATE identity.auth_sessions SET revoked_at = @now WHERE family_id = @familyId AND revoked_at IS NULL",
            new { familyId, now = now.UtcDateTime },
            cancellationToken);

    public Task<int> RevokeAllForUserAsync(Guid userId, Guid? exceptFamilyId, DateTimeOffset now, CancellationToken cancellationToken) =>
        session.ExecuteAsync(
            "UPDATE identity.auth_sessions SET revoked_at = @now WHERE user_id = @userId AND revoked_at IS NULL AND (@exceptFamilyId::uuid IS NULL OR family_id <> @exceptFamilyId)",
            new { userId, exceptFamilyId, now = now.UtcDateTime },
            cancellationToken);
}

internal sealed class AttemptStore(IDbSession session) : IAttemptStore
{
    public Task RecordLoginAsync(LoginAttempt attempt, CancellationToken cancellationToken) =>
        session.ExecuteAsync(
            "INSERT INTO identity.login_attempts (id, username, user_id, ip, succeeded, attempted_at) VALUES (@Id, @Username, @UserId, @Ip, @Succeeded, @at)",
            new { attempt.Id, attempt.Username, attempt.UserId, attempt.Ip, attempt.Succeeded, at = attempt.AttemptedAt.UtcDateTime },
            cancellationToken);

    public async Task<int> CountUserFailuresSinceAsync(Guid userId, DateTimeOffset since, CancellationToken cancellationToken) =>
        await session.QuerySingleOrDefaultAsync<int>(
            "SELECT count(*)::int FROM identity.login_attempts WHERE user_id = @userId AND NOT succeeded AND attempted_at > @since",
            new { userId, since = since.UtcDateTime },
            cancellationToken);

    public async Task<IReadOnlyList<DateTimeOffset>> GetIpFailuresSinceAsync(string ip, DateTimeOffset since, CancellationToken cancellationToken) =>
        ToOffsets(await session.QueryAsync<DateTime>(
            "SELECT attempted_at FROM identity.login_attempts WHERE ip = @ip AND NOT succeeded AND attempted_at > @since ORDER BY attempted_at DESC LIMIT 200",
            new { ip, since = since.UtcDateTime },
            cancellationToken));

    public Task RecordPinAsync(PinAttempt attempt, CancellationToken cancellationToken) =>
        session.ExecuteAsync(
            "INSERT INTO identity.pin_attempts (id, scope_key, terminal_id, target_user_id, succeeded, attempted_at) VALUES (@Id, @ScopeKey, @TerminalId, @TargetUserId, @Succeeded, @at)",
            new { attempt.Id, attempt.ScopeKey, attempt.TerminalId, attempt.TargetUserId, attempt.Succeeded, at = attempt.AttemptedAt.UtcDateTime },
            cancellationToken);

    public async Task<IReadOnlyList<DateTimeOffset>> GetPinFailuresSinceAsync(string scopeKey, DateTimeOffset since, CancellationToken cancellationToken) =>
        ToOffsets(await session.QueryAsync<DateTime>(
            "SELECT attempted_at FROM identity.pin_attempts WHERE scope_key = @scopeKey AND NOT succeeded AND attempted_at > @since ORDER BY attempted_at DESC LIMIT 200",
            new { scopeKey, since = since.UtcDateTime },
            cancellationToken));

    private static IReadOnlyList<DateTimeOffset> ToOffsets(IEnumerable<DateTime> values) =>
        values.Select(v => new DateTimeOffset(DateTime.SpecifyKind(v, DateTimeKind.Utc))).ToList();
}

internal sealed class OverrideTokenRepository(IdentityDbContext db) : IOverrideTokenRepository
{
    public void Add(OverrideToken token) => db.OverrideTokens.Add(token);
}

internal sealed class ApiKeyRepository(IdentityDbContext db) : IApiKeyRepository
{
    public void Add(ApiKey key) => db.ApiKeys.Add(key);

    public Task<ApiKey?> GetAsync(Guid id, CancellationToken cancellationToken) => db.ApiKeys.SingleOrDefaultAsync(k => k.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ApiKey>> ListAsync(Guid? userId, CancellationToken cancellationToken) =>
        await db.ApiKeys.AsNoTracking().Where(k => userId == null || k.UserId == userId).OrderByDescending(k => k.CreatedAt).ToListAsync(cancellationToken);
}

internal sealed class SecuritySettingsRepository(IdentityDbContext db) : ISecuritySettingsRepository
{
    public async Task<SecuritySettings> GetAsync(CancellationToken cancellationToken)
    {
        var settings = await db.SecuritySettings.FirstOrDefaultAsync(cancellationToken);
        if (settings is not null)
        {
            return settings;
        }

        settings = SecuritySettings.CreateDefault();
        db.SecuritySettings.Add(settings);
        return settings;
    }
}
