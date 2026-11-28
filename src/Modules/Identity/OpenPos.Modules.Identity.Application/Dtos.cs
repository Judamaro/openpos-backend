// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application;

/// <summary>A role assignment of a user as shown to administrators.</summary>
/// <param name="RoleId">The assigned role.</param>
/// <param name="RoleCode">The code of the assigned role.</param>
/// <param name="BranchId">The branch the assignment is restricted to, or null for all branches.</param>
public sealed record RoleAssignmentDto(Guid RoleId, string RoleCode, Guid? BranchId);

/// <summary>A user as seen by administrators. Never carries the password or PIN hashes.</summary>
/// <param name="Id">The user identifier.</param>
/// <param name="Username">The username.</param>
/// <param name="FullName">The full name.</param>
/// <param name="Email">The email address, or null.</param>
/// <param name="AvatarUrl">The avatar URL, or null.</param>
/// <param name="Status">The lifecycle state of the account.</param>
/// <param name="IsServiceAccount">Whether the user is a service account.</param>
/// <param name="MustChangePassword">Whether the user must change the password at the next login.</param>
/// <param name="HasPin">Whether the user has a PIN.</param>
/// <param name="LastLoginAt">The instant of the last login, or null.</param>
/// <param name="LockedUntil">The instant the lock expires, or null.</param>
/// <param name="Roles">The role assignments.</param>
/// <param name="Version">The optimistic concurrency version.</param>
public sealed record UserDto(
    Guid Id,
    string Username,
    string FullName,
    string? Email,
    string? AvatarUrl,
    UserStatus Status,
    bool IsServiceAccount,
    bool MustChangePassword,
    bool HasPin,
    DateTimeOffset? LastLoginAt,
    DateTimeOffset? LockedUntil,
    IReadOnlyList<RoleAssignmentDto> Roles,
    int Version) : IVersioned;

/// <summary>Name and avatar of a cashier of the terminal's branch (CFG-03): nothing secret.</summary>
/// <param name="Id">The user identifier.</param>
/// <param name="Username">The username.</param>
/// <param name="FullName">The full name.</param>
/// <param name="AvatarUrl">The avatar URL, or null.</param>
public sealed record CashierDto(Guid Id, string Username, string FullName, string? AvatarUrl);

/// <summary>A role as seen by administrators.</summary>
/// <param name="Id">The role identifier.</param>
/// <param name="Code">The role code.</param>
/// <param name="Name">The display name.</param>
/// <param name="IsSystem">Whether the role is a system role.</param>
/// <param name="Limits">The numeric limits of the role.</param>
/// <param name="Permissions">The permission codes granted to the role.</param>
/// <param name="UserCount">How many users hold the role.</param>
/// <param name="Version">The optimistic concurrency version.</param>
public sealed record RoleDto(Guid Id, string Code, string Name, bool IsSystem, RoleLimitValues Limits, IReadOnlyList<string> Permissions, int UserCount, int Version) : IVersioned;

/// <summary>A permission of the catalog.</summary>
/// <param name="Code">The permission code.</param>
/// <param name="Module">The module it belongs to.</param>
/// <param name="Description">What it allows.</param>
/// <param name="IsSensitive">Whether it is sensitive.</param>
public sealed record PermissionDto(string Code, string Module, string Description, bool IsSensitive);

/// <summary>The signed-in user as returned with the tokens.</summary>
/// <param name="Id">The user identifier.</param>
/// <param name="Username">The username.</param>
/// <param name="FullName">The full name.</param>
/// <param name="Email">The email address, or null.</param>
/// <param name="AvatarUrl">The avatar URL, or null.</param>
public sealed record AuthUserDto(Guid Id, string Username, string FullName, string? Email, string? AvatarUrl);

/// <summary>Response of a login or a refresh.</summary>
/// <param name="AccessToken">The access token.</param>
/// <param name="RefreshToken">The refresh token; shown only here.</param>
/// <param name="ExpiresIn">The lifetime of the access token in seconds.</param>
/// <param name="TokenType">The token type, <c>Bearer</c>.</param>
/// <param name="User">The signed-in user.</param>
/// <param name="Permissions">The effective permission codes.</param>
/// <param name="Limits">The effective numeric limits.</param>
/// <param name="BranchId">The branch the session works for, or null.</param>
/// <param name="TerminalId">The terminal the session was started on, or null.</param>
/// <param name="RegisterId">The register the session works for, or null.</param>
/// <param name="MustChangePassword">Whether the user must change the password before anything else.</param>
public sealed record AuthTokensDto(
    string AccessToken,
    string RefreshToken,
    int ExpiresIn,
    string TokenType,
    AuthUserDto User,
    IReadOnlyList<string> Permissions,
    RoleLimitValues Limits,
    Guid? BranchId,
    Guid? TerminalId,
    Guid? RegisterId,
    bool MustChangePassword);

/// <summary>The effective permissions of the current session.</summary>
/// <param name="BranchId">The branch the permissions apply to, or null.</param>
/// <param name="Permissions">The effective permission codes.</param>
/// <param name="Limits">The effective numeric limits.</param>
/// <param name="PermVersion">The permission version of the user.</param>
/// <param name="MustChangePassword">Whether the user must change the password.</param>
public sealed record MyPermissionsDto(Guid? BranchId, IReadOnlyList<string> Permissions, RoleLimitValues Limits, int PermVersion, bool MustChangePassword);

/// <summary>A supervisor override authorization.</summary>
/// <param name="OverrideToken">The single-use token.</param>
/// <param name="ExpiresAt">The instant the token expires.</param>
/// <param name="AuthorizedBy">The supervisor who authorized the action.</param>
/// <param name="Permission">The permission the token authorizes.</param>
public sealed record OverrideTokenDto(string OverrideToken, DateTimeOffset ExpiresAt, Guid AuthorizedBy, string Permission);

/// <summary>An API key as seen by administrators. Never carries the secret.</summary>
/// <param name="Id">The key identifier.</param>
/// <param name="Name">The display name.</param>
/// <param name="UserId">The service account that owns the key.</param>
/// <param name="KeyPrefix">The displayable prefix of the key.</param>
/// <param name="Scopes">The permission codes the key is restricted to.</param>
/// <param name="LastUsedAt">The instant the key was last used, or null.</param>
/// <param name="ExpiresAt">The instant the key expires, or null.</param>
/// <param name="RevokedAt">The instant the key was revoked, or null.</param>
/// <param name="Version">The optimistic concurrency version.</param>
public sealed record ApiKeyDto(
    Guid Id,
    string Name,
    Guid UserId,
    string KeyPrefix,
    IReadOnlyList<string> Scopes,
    DateTimeOffset? LastUsedAt,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? RevokedAt,
    int Version) : IVersioned
{
    /// <summary>Maps an API key to its DTO.</summary>
    /// <param name="key">The API key.</param>
    /// <returns>The DTO.</returns>
    public static ApiKeyDto From(ApiKey key) => new(key.Id, key.Name, key.UserId, key.KeyPrefix, key.Scopes, key.LastUsedAt, key.ExpiresAt, key.RevokedAt, key.Version);
}

/// <summary>Response of the creation: the only time the full key (<c>pos_sk_...</c>) is ever shown.</summary>
/// <param name="Key">The created key.</param>
/// <param name="Secret">The full key.</param>
/// <param name="Version">The optimistic concurrency version.</param>
public sealed record CreatedApiKeyDto(ApiKeyDto Key, string Secret, int Version) : IVersioned;

/// <summary>The password and lockout policy.</summary>
/// <param name="MinLength">The minimum password length.</param>
/// <param name="LockoutThreshold">The failed attempts that lock an account.</param>
/// <param name="LockoutWindowMinutes">The window in which failures are counted.</param>
/// <param name="LockoutDurationMinutes">The duration of the first lock.</param>
/// <param name="Require2faForAdmins">Whether administrators must use a second factor (stored, not enforced yet).</param>
/// <param name="Version">The optimistic concurrency version.</param>
public sealed record SecuritySettingsDto(int MinLength, int LockoutThreshold, int LockoutWindowMinutes, int LockoutDurationMinutes, bool Require2faForAdmins, int Version) : IVersioned
{
    /// <summary>Maps the settings to their DTO.</summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The DTO.</returns>
    public static SecuritySettingsDto From(SecuritySettings settings) =>
        new(settings.MinLength, settings.LockoutThreshold, settings.LockoutWindowMinutes, settings.LockoutDurationMinutes, settings.Require2faForAdmins, settings.Version);
}

/// <summary>Result of an administrator password reset.</summary>
/// <param name="UserId">The user whose password was reset.</param>
/// <param name="TemporaryPassword">The generated temporary password, or null when the administrator chose it.</param>
public sealed record PasswordResetDto(Guid UserId, string? TemporaryPassword);
