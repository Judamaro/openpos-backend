// SPDX-License-Identifier: AGPL-3.0-or-later
using FluentValidation;
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Events;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Application.Abstractions.Security;
using OpenPos.Modules.Identity.Application.Abstractions;
using OpenPos.Modules.Identity.Application.Events;
using OpenPos.Modules.Identity.Application.Services;
using OpenPos.Modules.Identity.Domain;
using OpenPos.Modules.Organization.Contracts;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.Time;

namespace OpenPos.Modules.Identity.Application.Auth;

/// <summary>
/// Exchanges a refresh token for a new pair and rotates it (CFG-03 RN-4). Presenting a token that was already used means theft:
/// the whole family is revoked, <c>auth.token_reuse_detected</c> is published and the call fails with REFRESH_REUSED. The handler owns
/// its transaction so the revocation is committed although the result is a failure.
/// </summary>
public sealed record RefreshCommand(string RefreshToken) : ICommand<AuthTokensDto>, INonTransactionalCommand;

public sealed class RefreshCommandValidator : AbstractValidator<RefreshCommand>
{
    public RefreshCommandValidator() => RuleFor(c => c.RefreshToken).NotEmpty().MaximumLength(512);
}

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
    public async Task<Result<AuthTokensDto>> Handle(RefreshCommand command, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var session = await sessions.FindByRefreshHashAsync(hasher.Hash(command.RefreshToken), cancellationToken);
        if (session is null || session.RevokedAt is not null || session.IsExpired(now))
        {
            return Error.From(ErrorCodes.Unauthenticated, detail: "The refresh token is not valid");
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
            return Error.From(ErrorCodes.Unauthenticated, detail: "The session is no longer valid");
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

        return Error.From(ErrorCodes.RefreshReused, detail: "The refresh token was already used; the session was revoked");
    }
}

/// <summary>Revokes the current login session (all refresh tokens of its family).</summary>
public sealed record LogoutCommand : ICommand;

internal sealed class LogoutCommandHandler(IAuthSessionRepository sessions, IAuditLog audit, ICurrentActor actor, IClock clock) : ICommandHandler<LogoutCommand>
{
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
