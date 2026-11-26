// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Security;
using OpenPos.Modules.Identity.Application.Abstractions;
using OpenPos.Modules.Identity.Domain;
using OpenPos.SharedKernel.Time;

namespace OpenPos.Modules.Identity.Application.Services;

/// <summary>Creates login sessions and rotates refresh tokens, issuing the access token (JWT without permissions, CFG-03 RN-4).</summary>
internal sealed class SessionService(
    IJwtTokenService jwt,
    ISecureTokenGenerator generator,
    ITokenHasher hasher,
    IAuthSessionRepository sessions,
    IPermissionResolver permissions,
    ICurrentActor actor,
    IClock clock)
{
    /// <summary>Starts a new session family and returns the tokens. The caller saves changes.</summary>
    public Task<AuthTokensDto> StartAsync(User user, Guid? terminalId, Guid? branchId, Guid? registerId, CancellationToken cancellationToken)
    {
        var refresh = generator.GenerateToken(32);
        var session = AuthSession.Start(user.Id, terminalId, branchId, registerId, hasher.Hash(refresh), clock.UtcNow, actor.Ip, actor.UserAgent);
        sessions.Add(session);
        return BuildAsync(user, session, refresh, cancellationToken);
    }

    /// <summary>Creates the next refresh token of the family of <paramref name="current"/>. The caller saves changes.</summary>
    public Task<AuthTokensDto> RotateAsync(User user, AuthSession current, CancellationToken cancellationToken)
    {
        var refresh = generator.GenerateToken(32);
        var next = current.Next(hasher.Hash(refresh), clock.UtcNow, actor.Ip, actor.UserAgent);
        sessions.Add(next);
        return BuildAsync(user, next, refresh, cancellationToken);
    }

    private async Task<AuthTokensDto> BuildAsync(User user, AuthSession session, string refreshToken, CancellationToken cancellationToken)
    {
        var access = jwt.Issue(new AccessTokenSubject(user.Id, session.BranchId, session.TerminalId, session.RegisterId, session.FamilyId, user.PermVersion));
        var effective = await permissions.ResolveAsync(user.Id, session.BranchId, user.PermVersion, cancellationToken);
        return new AuthTokensDto(
            access.Token,
            refreshToken,
            (int)access.ExpiresIn.TotalSeconds,
            "Bearer",
            new AuthUserDto(user.Id, user.Username, user.FullName, user.Email, user.AvatarUrl),
            effective.Permissions.Order(StringComparer.Ordinal).ToList(),
            new RoleLimitValues(effective.Limits.MaxDiscountPercent, effective.Limits.MaxVoidAmount),
            session.BranchId,
            session.TerminalId,
            session.RegisterId,
            user.MustChangePassword);
    }
}
