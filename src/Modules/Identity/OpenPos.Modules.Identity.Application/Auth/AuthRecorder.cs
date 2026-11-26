// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Events;
using OpenPos.Application.Abstractions.Security;
using OpenPos.Modules.Identity.Application.Events;
using OpenPos.Modules.Identity.Domain;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Identity.Application.Auth;

/// <summary>Audit entries and events shared by the authentication handlers (SEG-01 RN-1: logins and failed attempts are audited).</summary>
internal sealed class AuthRecorder(IAuditLog audit, IEventBus events, ICurrentActor actor)
{
    public const string PasswordMethod = "password";
    public const string PinMethod = "pin";

    public async Task LoginFailedAsync(string username, Guid? userId, string method, string reason, CancellationToken cancellationToken)
    {
        await audit.RecordAsync(
            new AuditEntry("auth.login.failed", "user", userId?.ToString(), After: new { username, method, reason, ip = actor.Ip }, ActorId: null, TerminalId: actor.TerminalId),
            cancellationToken);
        await events.PublishAsync(new LoginFailed(username, method, reason, actor.Ip, userId), cancellationToken: cancellationToken);
    }

    public async Task LoginSucceededAsync(User user, string method, Guid? terminalId, Guid? branchId, CancellationToken cancellationToken)
    {
        await audit.RecordAsync(
            new AuditEntry("auth.login.succeeded", "user", user.Id.ToString(), After: new { user.Username, method }, ActorId: user.Id, TerminalId: terminalId, BranchId: branchId),
            cancellationToken);
        await events.PublishAsync(new LoginSucceeded(user.Id, user.Username, method, terminalId), branchId, cancellationToken);
    }

    public async Task AccountLockedAsync(User user, DateTimeOffset lockedUntil, CancellationToken cancellationToken)
    {
        await audit.RecordAsync(
            new AuditEntry("auth.account.locked", "user", user.Id.ToString(), After: new { user.Username, locked_until = lockedUntil, lockout_count = user.LockoutCount }),
            cancellationToken);
        await events.PublishAsync(new AccountLocked(user.Id, user.Username, lockedUntil, user.LockoutCount), cancellationToken: cancellationToken);
    }

    public static Error AccountLockedError(DateTimeOffset lockedUntil, DateTimeOffset now) =>
        Error.From(ErrorCodes.AccountLocked, detail: "The account is locked after too many failed attempts")
            .WithExtension("locked_until", lockedUntil)
            .WithRetryAfter(lockedUntil - now);

    public static Error InvalidCredentials() => Error.From(ErrorCodes.InvalidCredentials);
}
