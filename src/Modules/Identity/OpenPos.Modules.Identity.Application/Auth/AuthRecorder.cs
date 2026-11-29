// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application.Auth;

/// <summary>Audit entries and events shared by the authentication handlers (SEG-01 RN-1: logins and failed attempts are audited).</summary>
/// <param name="audit">The audit log.</param>
/// <param name="events">The event bus.</param>
/// <param name="actor">The current actor, used for the IP address and terminal.</param>
internal sealed class AuthRecorder(IAuditLog audit, IEventBus events, ICurrentActor actor)
{
    /// <summary>Login method name of password logins.</summary>
    public const string PasswordMethod = "password";
    /// <summary>Login method name of PIN logins.</summary>
    public const string PinMethod = "pin";

    /// <summary>Audits and publishes a failed login.</summary>
    /// <param name="username">The username that was typed.</param>
    /// <param name="userId">The matching user, or null.</param>
    /// <param name="method">The login method.</param>
    /// <param name="reason">Why it failed.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A task that completes when the entry and the event were recorded.</returns>
    public async Task LoginFailedAsync(string username, Guid? userId, string method, string reason, CancellationToken cancellationToken)
    {
        await audit.RecordAsync(
            new AuditEntry("auth.login.failed", "user", userId?.ToString(), After: new { username, method, reason, ip = actor.Ip }, ActorId: null, TerminalId: actor.TerminalId),
            cancellationToken);
        await events.PublishAsync(new LoginFailed(username, method, reason, actor.Ip, userId), cancellationToken: cancellationToken);
    }

    /// <summary>Audits and publishes a successful login.</summary>
    /// <param name="user">The signed-in user.</param>
    /// <param name="method">The login method.</param>
    /// <param name="terminalId">The terminal, or null.</param>
    /// <param name="branchId">The branch, or null.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A task that completes when the entry and the event were recorded.</returns>
    public async Task LoginSucceededAsync(User user, string method, Guid? terminalId, Guid? branchId, CancellationToken cancellationToken)
    {
        await audit.RecordAsync(
            new AuditEntry("auth.login.succeeded", "user", user.Id.ToString(), After: new { user.Username, method }, ActorId: user.Id, TerminalId: terminalId, BranchId: branchId),
            cancellationToken);
        await events.PublishAsync(new LoginSucceeded(user.Id, user.Username, method, terminalId), branchId, cancellationToken);
    }

    /// <summary>Audits and publishes the lock of an account.</summary>
    /// <param name="user">The locked user.</param>
    /// <param name="lockedUntil">The instant the lock expires.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A task that completes when the entry and the event were recorded.</returns>
    public async Task AccountLockedAsync(User user, DateTimeOffset lockedUntil, CancellationToken cancellationToken)
    {
        await audit.RecordAsync(
            new AuditEntry("auth.account.locked", "user", user.Id.ToString(), After: new { user.Username, locked_until = lockedUntil, lockout_count = user.LockoutCount }),
            cancellationToken);
        await events.PublishAsync(new AccountLocked(user.Id, user.Username, lockedUntil, user.LockoutCount), cancellationToken: cancellationToken);
    }

    /// <summary>Builds the error returned while an account is locked.</summary>
    /// <param name="lockedUntil">The instant the lock expires.</param>
    /// <param name="now">The current instant.</param>
    /// <returns>ACCOUNT_LOCKED with the lock expiry and a retry-after hint.</returns>
    public static Error AccountLockedError(DateTimeOffset lockedUntil, DateTimeOffset now) =>
        AuthErrors.AccountLocked()
            .WithExtension("locked_until", lockedUntil)
            .WithRetryAfter(lockedUntil - now);
}
