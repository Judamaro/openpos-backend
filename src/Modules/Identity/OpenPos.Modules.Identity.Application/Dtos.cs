// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Modules.Identity.Domain;
using OpenPos.SharedKernel.Domain;

namespace OpenPos.Modules.Identity.Application;

public sealed record RoleAssignmentDto(Guid RoleId, string RoleCode, Guid? BranchId);

/// <summary>A user as seen by administrators. Never carries the password or PIN hashes.</summary>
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
public sealed record CashierDto(Guid Id, string Username, string FullName, string? AvatarUrl);

public sealed record RoleDto(Guid Id, string Code, string Name, bool IsSystem, RoleLimitValues Limits, IReadOnlyList<string> Permissions, int UserCount, int Version) : IVersioned;

public sealed record PermissionDto(string Code, string Module, string Description, bool IsSensitive);

public sealed record AuthUserDto(Guid Id, string Username, string FullName, string? Email, string? AvatarUrl);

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

public sealed record MyPermissionsDto(Guid? BranchId, IReadOnlyList<string> Permissions, RoleLimitValues Limits, int PermVersion, bool MustChangePassword);

public sealed record OverrideTokenDto(string OverrideToken, DateTimeOffset ExpiresAt, Guid AuthorizedBy, string Permission);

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
    public static ApiKeyDto From(ApiKey k) => new(k.Id, k.Name, k.UserId, k.KeyPrefix, k.Scopes, k.LastUsedAt, k.ExpiresAt, k.RevokedAt, k.Version);
}

/// <summary>Response of the creation: the only time the full key (<c>pos_sk_...</c>) is ever shown.</summary>
public sealed record CreatedApiKeyDto(ApiKeyDto Key, string Secret, int Version) : IVersioned;

public sealed record SecuritySettingsDto(int MinLength, int LockoutThreshold, int LockoutWindowMinutes, int LockoutDurationMinutes, bool Require2faForAdmins, int Version) : IVersioned
{
    public static SecuritySettingsDto From(SecuritySettings s) =>
        new(s.MinLength, s.LockoutThreshold, s.LockoutWindowMinutes, s.LockoutDurationMinutes, s.Require2faForAdmins, s.Version);
}

public sealed record PasswordResetDto(Guid UserId, string? TemporaryPassword);
