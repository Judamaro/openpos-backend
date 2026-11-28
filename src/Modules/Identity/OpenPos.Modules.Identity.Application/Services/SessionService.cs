// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application.Services;

/// <summary>Creates login sessions and rotates refresh tokens, issuing the access token (JWT without permissions, CFG-03 RN-4).</summary>
/// <param name="jwt">Issues the access token.</param>
/// <param name="generator">Generates the refresh token.</param>
/// <param name="hasher">Hashes the refresh token.</param>
/// <param name="sessions">The refresh token repository.</param>
/// <param name="permissions">Resolves the effective permissions.</param>
/// <param name="actor">The current actor, used for the IP address and user agent.</param>
/// <param name="clock">The clock.</param>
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
    /// <param name="user">The signed-in user.</param>
    /// <param name="terminalId">The terminal, or null for web sessions.</param>
    /// <param name="branchId">The branch the session works for, or null.</param>
    /// <param name="registerId">The register the session works for, or null.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The access and refresh tokens.</returns>
    public Task<AuthTokensDto> StartAsync(User user, Guid? terminalId, Guid? branchId, Guid? registerId, CancellationToken cancellationToken)
    {
        var refresh = generator.GenerateToken(32);
        var session = AuthSession.Start(user.Id, terminalId, branchId, registerId, hasher.Hash(refresh), clock.UtcNow, actor.Ip, actor.UserAgent);
        sessions.Add(session);
        return BuildAsync(user, session, refresh, cancellationToken);
    }

    /// <summary>Creates the next refresh token of the family of <paramref name="current"/>. The caller saves changes.</summary>
    /// <param name="user">The user of the session.</param>
    /// <param name="current">The refresh token being exchanged.</param>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>The new access and refresh tokens.</returns>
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
