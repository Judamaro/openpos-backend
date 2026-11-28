// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application.Auth;

/// <summary>
/// Exchanges a refresh token for a new pair and rotates it (CFG-03 RN-4). Presenting a token that was already used means theft:
/// the whole family is revoked, <c>auth.token_reuse_detected</c> is published and the call fails with REFRESH_REUSED. The handler owns
/// its transaction so the revocation is committed although the result is a failure.
/// </summary>
/// <param name="RefreshToken">The refresh token to exchange.</param>
public sealed record RefreshCommand(string RefreshToken) : ICommand<AuthTokensDto>, INonTransactionalCommand;

/// <summary>Validates <see cref="RefreshCommand" />.</summary>
internal sealed class RefreshCommandValidator : AbstractValidator<RefreshCommand>
{
    /// <summary>Initializes a new instance of the <see cref="RefreshCommandValidator" /> class.</summary>
    public RefreshCommandValidator() => RuleFor(command => command.RefreshToken).NotEmpty().MaximumLength(512);
}

/// <summary>Handles <see cref="RefreshCommand" />.</summary>
/// <param name="sessions">The refresh token repository.</param>
/// <param name="users">The user repository.</param>
/// <param name="terminals">Resolves the terminal of the session.</param>
/// <param name="sessionService">Rotates the refresh token.</param>
/// <param name="hasher">Hashes the presented token.</param>
/// <param name="identityUnitOfWork">Flushes the module changes.</param>
/// <param name="unitOfWork">The transaction owned by the handler.</param>
/// <param name="audit">The audit log.</param>
/// <param name="events">The event bus.</param>
/// <param name="actor">The current actor, used for the IP address.</param>
/// <param name="clock">The clock.</param>
internal sealed class RefreshCommandHandler(
    IAuthSessionRepository sessions,
    IUserRepository users,
    ITerminalDirectory terminals,
    SessionService sessionService,
    ITokenHasher hasher,
    IIdentityUnitOfWork identityUnitOfWork,
    IUnitOfWork unitOfWork,
    IAuditLog audit,
    IEventBus events,
    ICurrentActor actor,
    IClock clock) : ICommandHandler<RefreshCommand, AuthTokensDto>
{
    /// <inheritdoc />
    public async Task<Result<AuthTokensDto>> Handle(RefreshCommand command, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var session = await sessions.FindByRefreshHashAsync(hasher.Hash(command.RefreshToken), cancellationToken);
        if (session is null || session.RevokedAt is not null || session.IsExpired(now))
        {
            return AuthErrors.InvalidRefreshToken();
        }

        if (session.UsedAt is not null)
        {
            return await RevokeAsReuseAsync(session, now, cancellationToken);
        }

        var user = await users.GetAsync(session.UserId, cancellationToken);
        var terminal = session.TerminalId is { } terminalId ? await terminals.GetAsync(terminalId, cancellationToken) : null;
        if (user is null || user.IsDisabled || (session.TerminalId is not null && terminal is not { IsActive: true }))
        {
            await using var revokeScope = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);
            await sessions.RevokeFamilyAsync(session.FamilyId, now, cancellationToken);
            await revokeScope.CommitAsync(cancellationToken);
            return AuthErrors.SessionNoLongerValid();
        }

        await using var scope = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);
        if (!await sessions.TryMarkUsedAsync(session.Id, now, cancellationToken))
        {
            // Lost a race with another use of the same token: treat it as a replay.
            var reuse = await RevokeAsReuseAsync(session, now, cancellationToken);
            await scope.CommitAsync(cancellationToken);
            return reuse;
        }

        var tokens = await sessionService.RotateAsync(user, session, cancellationToken);
        await identityUnitOfWork.SaveChangesAsync(cancellationToken);
        await scope.CommitAsync(cancellationToken);
        return tokens;
    }

    private async Task<Result<AuthTokensDto>> RevokeAsReuseAsync(AuthSession session, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // May run inside the caller's transaction (race path) or on its own (replay path).
        await using var scope = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);
        await sessions.RevokeFamilyAsync(session.FamilyId, now, cancellationToken);
        await audit.RecordAsync(
            new AuditEntry("auth.token.reuse_detected", "user", session.UserId.ToString(), After: new { family_id = session.FamilyId, ip = actor.Ip }, ActorId: session.UserId, TerminalId: session.TerminalId),
            cancellationToken);
        await events.PublishAsync(new TokenReuseDetected(session.UserId, session.FamilyId, actor.Ip), cancellationToken: cancellationToken);
        if (scope.IsOwner)
        {
            await scope.CommitAsync(cancellationToken);
        }

        return AuthErrors.RefreshReused();
    }
}

/// <summary>Revokes the current login session (all refresh tokens of its family).</summary>
public sealed record LogoutCommand : ICommand;

/// <summary>Handles <see cref="LogoutCommand" />.</summary>
/// <param name="sessions">The refresh token repository.</param>
/// <param name="audit">The audit log.</param>
/// <param name="actor">The current actor.</param>
/// <param name="clock">The clock.</param>
internal sealed class LogoutCommandHandler(IAuthSessionRepository sessions, IAuditLog audit, ICurrentActor actor, IClock clock) : ICommandHandler<LogoutCommand>
{
    /// <inheritdoc />
    public async Task<Result> Handle(LogoutCommand command, CancellationToken cancellationToken)
    {
        if (actor.SessionId is { } family)
        {
            await sessions.RevokeFamilyAsync(family, clock.UtcNow, cancellationToken);
        }

        await audit.RecordAsync(new AuditEntry("auth.logout", "user", actor.UserId?.ToString()), cancellationToken);
        return Result.Success();
    }
}
