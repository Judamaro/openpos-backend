// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Contracts.Events;

/// <summary><c>user.created</c>: a user was created.</summary>
/// <param name="UserId">The new user.</param>
/// <param name="Username">The username.</param>
/// <param name="FullName">The full name.</param>
/// <param name="IsServiceAccount">Whether the user is a service account.</param>
[IntegrationEventType("user.created")]
public sealed record UserCreated(Guid UserId, string Username, string FullName, bool IsServiceAccount) : IIntegrationEvent;

/// <summary><c>user.updated</c>: the profile, status or roles of a user changed.</summary>
/// <param name="UserId">The user.</param>
/// <param name="Username">The username.</param>
/// <param name="ChangedFields">The names of the fields that changed.</param>
[IntegrationEventType("user.updated")]
public sealed record UserUpdated(Guid UserId, string Username, IReadOnlyList<string> ChangedFields) : IIntegrationEvent;

/// <summary><c>user.disabled</c>: a user was disabled.</summary>
/// <param name="UserId">The user.</param>
/// <param name="Username">The username.</param>
[IntegrationEventType("user.disabled")]
public sealed record UserDisabled(Guid UserId, string Username) : IIntegrationEvent;

/// <summary><c>role.updated</c>: created, updated (permissions and limits), cloned or deleted.</summary>
/// <param name="RoleId">The role.</param>
/// <param name="Code">The role code.</param>
/// <param name="Change">What happened to the role.</param>
/// <param name="PermissionsAdded">The permission codes that were added.</param>
/// <param name="PermissionsRemoved">The permission codes that were removed.</param>
/// <param name="LimitsChanged">Whether the numeric limits changed.</param>
[IntegrationEventType("role.updated")]
public sealed record RoleUpdated(Guid RoleId, string Code, string Change, IReadOnlyList<string> PermissionsAdded, IReadOnlyList<string> PermissionsRemoved, bool LimitsChanged)
    : IIntegrationEvent;

/// <summary><c>override.granted</c>: a supervisor authorized a sensitive action.</summary>
/// <param name="Permission">The permission that was authorized.</param>
/// <param name="GrantedBy">The supervisor.</param>
/// <param name="GrantedTo">The user the authorization was granted to.</param>
/// <param name="Context">A free-text context, or null.</param>
[IntegrationEventType("override.granted")]
public sealed record OverrideGranted(string Permission, Guid GrantedBy, Guid GrantedTo, string? Context) : IIntegrationEvent;

/// <summary><c>auth.login_succeeded</c>: a user signed in.</summary>
/// <param name="UserId">The user.</param>
/// <param name="Username">The username.</param>
/// <param name="Method">The login method, <c>password</c> or <c>pin</c>.</param>
/// <param name="TerminalId">The terminal, or null for web logins.</param>
[IntegrationEventType("auth.login_succeeded")]
public sealed record LoginSucceeded(Guid UserId, string Username, string Method, Guid? TerminalId) : IIntegrationEvent;

/// <summary><c>auth.login_failed</c>: a sign-in attempt failed.</summary>
/// <param name="Username">The username that was typed.</param>
/// <param name="Method">The login method, <c>password</c> or <c>pin</c>.</param>
/// <param name="Reason">Why the attempt failed.</param>
/// <param name="Ip">The IP address of the client, or null.</param>
/// <param name="UserId">The matching user, or null.</param>
[IntegrationEventType("auth.login_failed")]
public sealed record LoginFailed(string Username, string Method, string Reason, string? Ip, Guid? UserId) : IIntegrationEvent;

/// <summary><c>auth.token_reuse_detected</c>: a used refresh token was presented again and its session was revoked.</summary>
/// <param name="UserId">The user.</param>
/// <param name="FamilyId">The revoked session.</param>
/// <param name="Ip">The IP address of the client, or null.</param>
[IntegrationEventType("auth.token_reuse_detected")]
public sealed record TokenReuseDetected(Guid UserId, Guid FamilyId, string? Ip) : IIntegrationEvent;

/// <summary><c>auth.account_locked</c>: an account was locked after too many failed attempts.</summary>
/// <param name="UserId">The user.</param>
/// <param name="Username">The username.</param>
/// <param name="LockedUntil">The instant the lock expires.</param>
/// <param name="LockoutCount">How many times in a row the account was locked.</param>
[IntegrationEventType("auth.account_locked")]
public sealed record AccountLocked(Guid UserId, string Username, DateTimeOffset LockedUntil, int LockoutCount) : IIntegrationEvent;

/// <summary><c>auth.password_changed</c>: a password was changed or reset.</summary>
/// <param name="UserId">The user.</param>
/// <param name="Username">The username.</param>
/// <param name="ByAdministrator">Whether an administrator reset it.</param>
[IntegrationEventType("auth.password_changed")]
public sealed record PasswordChanged(Guid UserId, string Username, bool ByAdministrator) : IIntegrationEvent;

/// <summary><c>api_key.created</c>: an API key was issued.</summary>
/// <param name="ApiKeyId">The key.</param>
/// <param name="Name">The display name of the key.</param>
/// <param name="UserId">The service account that owns the key.</param>
/// <param name="KeyPrefix">The displayable prefix of the key.</param>
[IntegrationEventType("api_key.created")]
public sealed record ApiKeyCreated(Guid ApiKeyId, string Name, Guid UserId, string KeyPrefix) : IIntegrationEvent;

/// <summary><c>api_key.revoked</c>: an API key was revoked.</summary>
/// <param name="ApiKeyId">The key.</param>
/// <param name="Name">The display name of the key.</param>
/// <param name="UserId">The service account that owns the key.</param>
[IntegrationEventType("api_key.revoked")]
public sealed record ApiKeyRevoked(Guid ApiKeyId, string Name, Guid UserId) : IIntegrationEvent;
