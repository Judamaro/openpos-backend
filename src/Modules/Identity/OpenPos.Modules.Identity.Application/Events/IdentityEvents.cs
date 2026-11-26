// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Events;

namespace OpenPos.Modules.Identity.Application.Events;

[IntegrationEventType("user.created")]
public sealed record UserCreated(Guid UserId, string Username, string FullName, bool IsServiceAccount) : IIntegrationEvent;

[IntegrationEventType("user.updated")]
public sealed record UserUpdated(Guid UserId, string Username, IReadOnlyList<string> ChangedFields) : IIntegrationEvent;

[IntegrationEventType("user.disabled")]
public sealed record UserDisabled(Guid UserId, string Username) : IIntegrationEvent;

/// <summary><c>role.updated</c>: created, updated (permissions and limits), cloned or deleted.</summary>
[IntegrationEventType("role.updated")]
public sealed record RoleUpdated(Guid RoleId, string Code, string Change, IReadOnlyList<string> PermissionsAdded, IReadOnlyList<string> PermissionsRemoved, bool LimitsChanged)
    : IIntegrationEvent;

[IntegrationEventType("override.granted")]
public sealed record OverrideGranted(string Permission, Guid GrantedBy, Guid GrantedTo, string? Context) : IIntegrationEvent;

[IntegrationEventType("auth.login_succeeded")]
public sealed record LoginSucceeded(Guid UserId, string Username, string Method, Guid? TerminalId) : IIntegrationEvent;

[IntegrationEventType("auth.login_failed")]
public sealed record LoginFailed(string Username, string Method, string Reason, string? Ip, Guid? UserId) : IIntegrationEvent;

[IntegrationEventType("auth.token_reuse_detected")]
public sealed record TokenReuseDetected(Guid UserId, Guid FamilyId, string? Ip) : IIntegrationEvent;

[IntegrationEventType("auth.account_locked")]
public sealed record AccountLocked(Guid UserId, string Username, DateTimeOffset LockedUntil, int LockoutCount) : IIntegrationEvent;

[IntegrationEventType("auth.password_changed")]
public sealed record PasswordChanged(Guid UserId, string Username, bool ByAdministrator) : IIntegrationEvent;

[IntegrationEventType("api_key.created")]
public sealed record ApiKeyCreated(Guid ApiKeyId, string Name, Guid UserId, string KeyPrefix) : IIntegrationEvent;

[IntegrationEventType("api_key.revoked")]
public sealed record ApiKeyRevoked(Guid ApiKeyId, string Name, Guid UserId) : IIntegrationEvent;
