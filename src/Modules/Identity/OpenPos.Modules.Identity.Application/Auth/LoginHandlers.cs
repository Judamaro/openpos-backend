// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application.Auth;

/// <summary>
/// Password login (CFG-03). Not wrapped by the transaction decorator: failed attempts, lockouts and their audit trail must be
/// committed even though the result is a failure, so the handler owns its transaction.
/// </summary>
/// <param name="Username">The username that was typed.</param>
/// <param name="Password">The password that was typed.</param>
/// <param name="DeviceToken">The device token of the terminal, or null for web logins.</param>
/// <param name="BranchId">The branch of a web session, or null for the main branch.</param>
public sealed record LoginCommand(string Username, string Password, string? DeviceToken, Guid? BranchId) : ICommand<AuthTokensDto>, INonTransactionalCommand;

/// <summary>Validates <see cref="LoginCommand" />.</summary>
internal sealed class LoginCommandValidator : AbstractValidator<LoginCommand>
{
    /// <summary>Initializes a new instance of the <see cref="LoginCommandValidator" /> class.</summary>
    public LoginCommandValidator()
    {
        RuleFor(command => command.Username).NotEmpty().MaximumLength(254);
        RuleFor(command => command.Password).NotEmpty().MaximumLength(1024);
    }
}

/// <summary>Handles <see cref="LoginCommand" />.</summary>
/// <param name="users">The user repository.</param>
/// <param name="securitySettings">The password and lockout policy.</param>
/// <param name="attempts">The attempt log behind the lockouts.</param>
/// <param name="hasher">Verifies and hashes passwords.</param>
/// <param name="sessionService">Starts the login session.</param>
/// <param name="terminals">Resolves the device token of a terminal.</param>
/// <param name="branches">Resolves the main branch.</param>
/// <param name="identityUnitOfWork">Flushes the module changes.</param>
/// <param name="unitOfWork">The transaction owned by the handler.</param>
/// <param name="recorder">Audits and publishes the outcome.</param>
/// <param name="actor">The current actor, used for the IP address.</param>
/// <param name="clock">The clock.</param>
internal sealed class LoginCommandHandler(
    IUserRepository users,
    ISecuritySettingsRepository securitySettings,
    IAttemptStore attempts,
    IPasswordHasher hasher,
    SessionService sessionService,
    ITerminalDirectory terminals,
    IBranchDirectory branches,
    IIdentityUnitOfWork identityUnitOfWork,
    IUnitOfWork unitOfWork,
    AuthRecorder recorder,
    ICurrentActor actor,
    IClock clock) : ICommandHandler<LoginCommand, AuthTokensDto>
{
    private static string? _dummyHash;

    /// <inheritdoc />
    public async Task<Result<AuthTokensDto>> Handle(LoginCommand command, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var username = command.Username.Trim().ToLowerInvariant();
        var ip = actor.Ip ?? "unknown";

        // 20 failures from one IP in 15 minutes block that IP for password login (SEG-03 RN-4).
        var ipFailures = await attempts.GetIpFailuresSinceAsync(ip, now - LockoutPolicy.IpWindow, cancellationToken);
        if (ipFailures.Count >= LockoutPolicy.IpFailureThreshold)
        {
            var unblockAt = ipFailures[LockoutPolicy.IpFailureThreshold - 1] + LockoutPolicy.IpWindow;
            return AuthErrors.AddressRateLimited(unblockAt - now);
        }

        var user = await users.GetByUsernameAsync(username, cancellationToken);
        if (user is not null && user.IsLockedAt(now))
        {
            return AuthRecorder.AccountLockedError(user.LockedUntil!.Value, now);
        }

        if (user is { IsServiceAccount: false, IsDisabled: false } && ImportedCredentials.IsPlaceholder(user.PasswordHash))
        {
            // Imported from another installation: no password can match, say what to do instead of a misleading "wrong password" (documented exception to SEG-03 RN-7).
            return AuthErrors.PasswordResetRequired();
        }

        var verified = false;
        if (user is null || user.IsServiceAccount)
        {
            // Same work for unknown users, so response time does not reveal whether the account exists (SEG-03 RN-7).
            hasher.Verify(command.Password, DummyHash());
        }
        else
        {
            verified = hasher.Verify(command.Password, user.PasswordHash) && !user.IsDisabled;
        }

        await using var scope = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);
        if (!verified || user is null)
        {
            var error = await RegisterFailureAsync(user, username, ip, now, cancellationToken);
            await scope.CommitAsync(cancellationToken);
            return error;
        }

        if (hasher.NeedsRehash(user.PasswordHash))
        {
            user.Rehash(hasher.Hash(command.Password));
        }

        user.RecordSuccessfulLogin(now);
        await attempts.RecordLoginAsync(LoginAttempt.Record(username, user.Id, ip, succeeded: true, now), cancellationToken);

        var terminal = await ResolveTerminalAsync(command.DeviceToken, cancellationToken);
        var branchId = terminal?.BranchId ?? command.BranchId ?? (await branches.GetMainAsync(cancellationToken))?.Id;
        var tokens = await sessionService.StartAsync(user, terminal?.TerminalId, branchId, terminal?.RegisterId, cancellationToken);
        await identityUnitOfWork.SaveChangesAsync(cancellationToken);
        await recorder.LoginSucceededAsync(user, AuthRecorder.PasswordMethod, terminal?.TerminalId, branchId, cancellationToken);
        await scope.CommitAsync(cancellationToken);
        return tokens;
    }

    private async Task<Error> RegisterFailureAsync(User? user, string username, string ip, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await attempts.RecordLoginAsync(LoginAttempt.Record(username, user?.Id, ip, succeeded: false, now), cancellationToken);
        var error = AuthErrors.InvalidCredentials();

        if (user is { IsServiceAccount: false, IsDisabled: false })
        {
            var settings = await securitySettings.GetAsync(cancellationToken);
            var since = now - settings.LockoutWindow;
            if (user.FailureBaselineAt is { } baseline && baseline > since)
            {
                since = baseline;
            }

            var failures = await attempts.CountUserFailuresSinceAsync(user.Id, since, cancellationToken);
            var lockedUntil = user.RegisterFailedAttempt(failures, settings.LockoutThreshold, settings.LockoutDuration, now);
            await identityUnitOfWork.SaveChangesAsync(cancellationToken);
            if (lockedUntil is { } until)
            {
                await recorder.AccountLockedAsync(user, until, cancellationToken);
                error = AuthRecorder.AccountLockedError(until, now);
            }
        }

        await recorder.LoginFailedAsync(username, user?.Id, AuthRecorder.PasswordMethod, "invalid_credentials", cancellationToken);
        return error;
    }

    /// <summary>A valid device token makes the session a terminal session; an unknown or revoked one is ignored (web session).</summary>
    private async Task<TerminalInfo?> ResolveTerminalAsync(string? deviceToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(deviceToken))
        {
            return null;
        }

        var terminal = await terminals.ResolveByDeviceTokenAsync(deviceToken, cancellationToken);
        return terminal is { IsActive: true } ? terminal : null;
    }

    private string DummyHash() => _dummyHash ??= hasher.Hash("openpos-timing-equalization-password");
}

/// <summary>PIN login (CFG-03): only with the <c>X-Device-Token</c> of an active terminal; 5 failures in 5 minutes lock the PIN on that terminal.</summary>
/// <param name="DeviceToken">The device token of the terminal.</param>
/// <param name="Username">The username of the cashier, or null when <paramref name="UserId" /> is given.</param>
/// <param name="UserId">The identifier of the cashier, or null when <paramref name="Username" /> is given.</param>
/// <param name="Pin">The PIN that was typed.</param>
public sealed record PinLoginCommand(string? DeviceToken, string? Username, Guid? UserId, string Pin) : ICommand<AuthTokensDto>, INonTransactionalCommand;

/// <summary>Validates <see cref="PinLoginCommand" />.</summary>
internal sealed class PinLoginCommandValidator : AbstractValidator<PinLoginCommand>
{
    /// <summary>Initializes a new instance of the <see cref="PinLoginCommandValidator" /> class.</summary>
    public PinLoginCommandValidator()
    {
        RuleFor(command => command.Pin).NotEmpty().MaximumLength(12);
        RuleFor(command => command).Must(command => !string.IsNullOrWhiteSpace(command.Username) || command.UserId is not null)
            .WithName("username").WithMessage("username or user_id is required");
    }
}

/// <summary>Handles <see cref="PinLoginCommand" />.</summary>
/// <param name="users">The user repository.</param>
/// <param name="attempts">The attempt log behind the PIN lockout.</param>
/// <param name="hasher">Verifies and hashes PINs.</param>
/// <param name="sessionService">Starts the login session.</param>
/// <param name="terminals">Resolves the device token of a terminal.</param>
/// <param name="identityUnitOfWork">Flushes the module changes.</param>
/// <param name="unitOfWork">The transaction owned by the handler.</param>
/// <param name="recorder">Audits and publishes the outcome.</param>
/// <param name="clock">The clock.</param>
internal sealed class PinLoginCommandHandler(
    IUserRepository users,
    IAttemptStore attempts,
    IPasswordHasher hasher,
    SessionService sessionService,
    ITerminalDirectory terminals,
    IIdentityUnitOfWork identityUnitOfWork,
    IUnitOfWork unitOfWork,
    AuthRecorder recorder,
    IClock clock) : ICommandHandler<PinLoginCommand, AuthTokensDto>
{
    private static string? _dummyHash;

    /// <inheritdoc />
    public async Task<Result<AuthTokensDto>> Handle(PinLoginCommand command, CancellationToken cancellationToken)
    {
        var terminal = string.IsNullOrWhiteSpace(command.DeviceToken)
            ? null
            : await terminals.ResolveByDeviceTokenAsync(command.DeviceToken, cancellationToken);
        if (terminal is not { IsActive: true })
        {
            return AuthErrors.PinLoginRequiresTerminal();
        }

        var now = clock.UtcNow;
        var scope = PinAttempt.ScopeForTerminal(terminal.TerminalId);
        var failures = await attempts.GetPinFailuresSinceAsync(scope, now - LockoutPolicy.PinWindow, cancellationToken);
        if (failures.Count >= LockoutPolicy.PinFailureThreshold)
        {
            return PinLocked(failures[0] + LockoutPolicy.PinLockDuration, now);
        }

        var user = command.UserId is { } id
            ? await users.GetAsync(id, cancellationToken)
            : await users.GetByUsernameAsync(command.Username!.Trim().ToLowerInvariant(), cancellationToken);
        var label = user?.Username ?? command.Username?.Trim().ToLowerInvariant() ?? command.UserId?.ToString() ?? string.Empty;

        if (user is not null && user.IsLockedAt(now))
        {
            return AuthRecorder.AccountLockedError(user.LockedUntil!.Value, now);
        }

        var eligible = user is { IsServiceAccount: false, IsDisabled: false, PinHash: not null } && user.HasAssignmentFor(terminal.BranchId);
        var verified = eligible
            ? hasher.Verify(command.Pin, user!.PinHash!)
            : hasher.Verify(command.Pin, _dummyHash ??= hasher.Hash("openpos-timing-equalization-pin"));

        await using var tx = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);
        if (!eligible || !verified)
        {
            await attempts.RecordPinAsync(PinAttempt.Record(scope, terminal.TerminalId, user?.Id, succeeded: false, now), cancellationToken);
            await recorder.LoginFailedAsync(label, user?.Id, AuthRecorder.PinMethod, "invalid_pin", cancellationToken);
            Error error = AuthErrors.InvalidCredentials();
            if (failures.Count + 1 >= LockoutPolicy.PinFailureThreshold)
            {
                error = PinLocked(now + LockoutPolicy.PinLockDuration, now);
            }

            await tx.CommitAsync(cancellationToken);
            return error;
        }

        user!.RecordSuccessfulLogin(now);
        await attempts.RecordPinAsync(PinAttempt.Record(scope, terminal.TerminalId, user.Id, succeeded: true, now), cancellationToken);
        var tokens = await sessionService.StartAsync(user, terminal.TerminalId, terminal.BranchId, terminal.RegisterId, cancellationToken);
        await identityUnitOfWork.SaveChangesAsync(cancellationToken);
        await recorder.LoginSucceededAsync(user, AuthRecorder.PinMethod, terminal.TerminalId, terminal.BranchId, cancellationToken);
        await tx.CommitAsync(cancellationToken);
        return tokens;
    }

    private static Error PinLocked(DateTimeOffset until, DateTimeOffset now) =>
        AuthErrors.PinLockedOnTerminal()
            .WithExtension("locked_until", until)
            .WithRetryAfter(until - now);
}
