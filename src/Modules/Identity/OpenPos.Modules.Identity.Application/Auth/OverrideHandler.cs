// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application.Auth;

/// <summary>
/// A supervisor authorizes one sensitive action of the signed-in user with their PIN (CFG-02 RN-6). The result is a single-use
/// <c>X-Override-Token</c> valid 60 seconds. Wrong PINs count against the terminal's PIN lockout; failures are committed.
/// </summary>
/// <param name="SupervisorUsername">The username of the supervisor.</param>
/// <param name="Pin">The PIN of the supervisor.</param>
/// <param name="Permission">The sensitive permission to authorize.</param>
/// <param name="Context">A free-text context, or null.</param>
public sealed record OverrideCommand(string SupervisorUsername, string Pin, string Permission, string? Context) : ICommand<OverrideTokenDto>, INonTransactionalCommand;

/// <summary>Validates <see cref="OverrideCommand" />.</summary>
internal sealed class OverrideCommandValidator : AbstractValidator<OverrideCommand>
{
    /// <summary>Initializes a new instance of the <see cref="OverrideCommandValidator" /> class.</summary>
    public OverrideCommandValidator()
    {
        RuleFor(command => command.SupervisorUsername).NotEmpty().MaximumLength(254);
        RuleFor(command => command.Pin).NotEmpty().MaximumLength(12);
        RuleFor(command => command.Permission).NotEmpty().Must(PermissionCodes.IsSensitive).WithMessage("must be a sensitive permission of Annex A");
        RuleFor(command => command.Context).MaximumLength(2000);
    }
}

/// <summary>Handles <see cref="OverrideCommand" />.</summary>
/// <param name="users">The user repository.</param>
/// <param name="permissions">Resolves the permissions of the supervisor.</param>
/// <param name="attempts">The attempt log behind the PIN lockout.</param>
/// <param name="tokens">The override token repository.</param>
/// <param name="identityUnitOfWork">Flushes the module changes.</param>
/// <param name="unitOfWork">The transaction owned by the handler.</param>
/// <param name="hasher">Verifies PINs.</param>
/// <param name="tokenHasher">Hashes the override token.</param>
/// <param name="generator">Generates the override token.</param>
/// <param name="audit">The audit log.</param>
/// <param name="events">The event bus.</param>
/// <param name="actor">The current actor.</param>
/// <param name="clock">The clock.</param>
internal sealed class OverrideCommandHandler(
    IUserRepository users,
    IPermissionResolver permissions,
    IAttemptStore attempts,
    IOverrideTokenRepository tokens,
    IIdentityUnitOfWork identityUnitOfWork,
    IUnitOfWork unitOfWork,
    IPasswordHasher hasher,
    ITokenHasher tokenHasher,
    ISecureTokenGenerator generator,
    IAuditLog audit,
    IEventBus events,
    ICurrentActor actor,
    IClock clock) : ICommandHandler<OverrideCommand, OverrideTokenDto>
{
    private static string? _dummyHash;

    /// <inheritdoc />
    public async Task<Result<OverrideTokenDto>> Handle(OverrideCommand command, CancellationToken cancellationToken)
    {
        if (actor.UserId is not { } actingUser)
        {
            return AuthErrors.Unauthenticated();
        }

        var now = clock.UtcNow;
        var scope = actor.TerminalId is { } terminalId ? PinAttempt.ScopeForTerminal(terminalId) : PinAttempt.ScopeForUser(actingUser);
        var failures = await attempts.GetPinFailuresSinceAsync(scope, now - LockoutPolicy.PinWindow, cancellationToken);
        if (failures.Count >= LockoutPolicy.PinFailureThreshold)
        {
            return PinLocked(failures[0] + LockoutPolicy.PinLockDuration, now);
        }

        var username = command.SupervisorUsername.Trim().ToLowerInvariant();
        var supervisor = await users.GetByUsernameAsync(username, cancellationToken);
        var eligible = supervisor is { IsServiceAccount: false, IsDisabled: false, PinHash: not null };
        var pinOk = eligible
            ? hasher.Verify(command.Pin, supervisor!.PinHash!)
            : hasher.Verify(command.Pin, _dummyHash ??= hasher.Hash("openpos-timing-equalization-pin"));

        // The supervisor must hold the permission in the branch of the requesting user (spec CFG-02 RN-6).
        var holdsPermission = false;
        if (eligible && pinOk)
        {
            var effective = await permissions.ResolveAsync(supervisor!.Id, actor.BranchId, supervisor.PermVersion, cancellationToken);
            holdsPermission = effective.Permissions.Contains(command.Permission);
        }

        await using var tx = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);
        if (!eligible || !pinOk || !holdsPermission)
        {
            await attempts.RecordPinAsync(PinAttempt.Record(scope, actor.TerminalId, supervisor?.Id, succeeded: false, now), cancellationToken);
            await audit.RecordAsync(
                new AuditEntry(
                    "security.override.rejected",
                    "permission",
                    command.Permission,
                    After: new { supervisor = username, reason = pinOk && eligible ? "permission_not_held" : "invalid_credentials" }),
                cancellationToken);
            Error error = AuthErrors.OverrideNotAuthorized();
            if (failures.Count + 1 >= LockoutPolicy.PinFailureThreshold)
            {
                error = PinLocked(now + LockoutPolicy.PinLockDuration, now);
            }

            await tx.CommitAsync(cancellationToken);
            return error;
        }

        var raw = generator.GenerateToken(32);
        var token = OverrideToken.Issue(tokenHasher.Hash(raw), command.Permission, supervisor!.Id, actingUser, command.Context, now);
        tokens.Add(token);
        await identityUnitOfWork.SaveChangesAsync(cancellationToken);
        await attempts.RecordPinAsync(PinAttempt.Record(scope, actor.TerminalId, supervisor.Id, succeeded: true, now), cancellationToken);
        await audit.RecordAsync(
            new AuditEntry(
                "security.override.granted",
                "permission",
                command.Permission,
                After: new { permission = command.Permission, supervisor = supervisor.Username, granted_to = actingUser, context = command.Context },
                AuthorizedBy: supervisor.Id),
            cancellationToken);
        await events.PublishAsync(new OverrideGranted(command.Permission, supervisor.Id, actingUser, command.Context), cancellationToken: cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return new OverrideTokenDto(raw, token.ExpiresAt, supervisor.Id, command.Permission);
    }

    private static Error PinLocked(DateTimeOffset until, DateTimeOffset now) =>
        AuthErrors.OverridePinLocked()
            .WithExtension("locked_until", until)
            .WithRetryAfter(until - now);
}
