// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Pagination;
using OpenPos.Application.Abstractions.Security;
using OpenPos.Modules.Identity.Domain;

namespace OpenPos.Modules.Identity.Application.Abstractions;

/// <summary>Persistence port of the module: flushes tracked aggregates inside the request transaction.</summary>
public interface IIdentityUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public interface IUserRepository
{
    void Add(User user);

    /// <summary>The user with its role assignments, tracked.</summary>
    Task<User?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken);

    Task<bool> UsernameExistsAsync(string username, CancellationToken cancellationToken);

    Task<bool> EmailExistsAsync(string email, Guid? exceptUserId, CancellationToken cancellationToken);

    /// <summary>Hashes of the PINs of the other active users that work in any of the branches (null entry = all branches).</summary>
    Task<IReadOnlyList<string>> GetOtherPinHashesInScopeAsync(Guid exceptUserId, IReadOnlyCollection<Guid?> branchIds, CancellationToken cancellationToken);

    /// <summary>True when an active user already holds the admin role (the setup wizard must not create a second first admin).</summary>
    Task<bool> AnyActiveAdminAsync(CancellationToken cancellationToken);
}

/// <summary>Serializes every change that could remove the last administrator (spec CFG-02 RN-3, concurrency test).</summary>
public interface IAdminGuard
{
    /// <summary>Takes a transaction-scoped advisory lock; call it before reading anything the check depends on.</summary>
    Task LockAsync(CancellationToken cancellationToken);

    /// <summary>Active (not disabled) users holding the admin role on at least one assignment, other than <paramref name="exceptUserId"/>.</summary>
    Task<int> CountOtherActiveAdminsAsync(Guid exceptUserId, CancellationToken cancellationToken);
}

public interface IRoleRepository
{
    void Add(Role role);

    void Remove(Role role);

    /// <summary>The role with its permissions, tracked.</summary>
    Task<Role?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<Role?> GetByCodeAsync(string code, CancellationToken cancellationToken);

    Task<IReadOnlyList<Role>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);

    /// <summary>Increments <c>perm_version</c> of every user holding the role, so their tokens become stale.</summary>
    Task BumpPermVersionForRoleAsync(Guid roleId, CancellationToken cancellationToken);

    Task<IReadOnlyList<string>> GetUnknownPermissionCodesAsync(IReadOnlyCollection<string> codes, CancellationToken cancellationToken);
}

public interface IAuthSessionRepository
{
    void Add(AuthSession session);

    Task<AuthSession?> FindByRefreshHashAsync(string refreshHash, CancellationToken cancellationToken);

    /// <summary>Atomically marks the token as used; false when it was already used or revoked (a concurrent refresh or a replay).</summary>
    Task<bool> TryMarkUsedAsync(Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken);

    Task<int> RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken);

    Task<int> RevokeAllForUserAsync(Guid userId, Guid? exceptFamilyId, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>Attempt log behind the DB-backed lockouts (user, IP and PIN). Writes are immediate on the session connection.</summary>
public interface IAttemptStore
{
    Task RecordLoginAsync(LoginAttempt attempt, CancellationToken cancellationToken);

    Task<int> CountUserFailuresSinceAsync(Guid userId, DateTimeOffset since, CancellationToken cancellationToken);

    /// <summary>Instants of the failed password logins from the IP since <paramref name="since"/>, newest first (at most 200).</summary>
    Task<IReadOnlyList<DateTimeOffset>> GetIpFailuresSinceAsync(string ip, DateTimeOffset since, CancellationToken cancellationToken);

    Task RecordPinAsync(PinAttempt attempt, CancellationToken cancellationToken);

    /// <summary>Instants of the failed PINs of the scope since <paramref name="since"/>, newest first (at most 200).</summary>
    Task<IReadOnlyList<DateTimeOffset>> GetPinFailuresSinceAsync(string scopeKey, DateTimeOffset since, CancellationToken cancellationToken);
}

public interface IOverrideTokenRepository
{
    void Add(OverrideToken token);
}

public interface IApiKeyRepository
{
    void Add(ApiKey key);

    Task<ApiKey?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<ApiKey>> ListAsync(Guid? userId, CancellationToken cancellationToken);
}

public interface ISecuritySettingsRepository
{
    /// <summary>The single settings row, tracked (created with the defaults when missing).</summary>
    Task<SecuritySettings> GetAsync(CancellationToken cancellationToken);
}

/// <summary>Local list of compromised passwords (embedded resource, SEG-03 RN-1).</summary>
public interface ICompromisedPasswordList
{
    bool Contains(string password);
}

/// <summary>Effective permissions of a user in a branch (union of the roles assigned there or on all branches).</summary>
public sealed record EffectivePermissions(IReadOnlySet<string> Permissions, RoleLimits Limits);

/// <summary>Loads effective permissions from the database, cached by (user, branch, perm_version).</summary>
public interface IPermissionResolver
{
    Task<EffectivePermissions> ResolveAsync(Guid userId, Guid? branchId, int permVersion, CancellationToken cancellationToken);
}

/// <summary>Read side (Dapper) of users, roles and cashiers.</summary>
public interface IIdentityReadModel
{
    Task<UserDto?> GetUserAsync(Guid id, CancellationToken cancellationToken);

    Task<CursorPage<UserDto>> SearchUsersAsync(string? query, UserStatus? status, int limit, string? cursor, CancellationToken cancellationToken);

    /// <summary>Active, non-service users with a PIN who work in the branch, ordered by name. Never exposes hashes.</summary>
    Task<IReadOnlyList<CashierDto>> ListCashiersAsync(Guid branchId, CancellationToken cancellationToken);

    Task<RoleDto?> GetRoleAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<RoleDto>> ListRolesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<PermissionDto>> ListPermissionsAsync(CancellationToken cancellationToken);
}
