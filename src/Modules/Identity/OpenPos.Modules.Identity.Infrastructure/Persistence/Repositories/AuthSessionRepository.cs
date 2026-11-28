// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Persistence.Repositories;

/// <summary>Entity Framework Core implementation of <see cref="IAuthSessionRepository" />.</summary>
/// <param name="db">The Identity context.</param>
/// <param name="session">The database session for the atomic statements.</param>
internal sealed class AuthSessionRepository(IdentityDbContext db, IDbSession session) : IAuthSessionRepository
{
    /// <inheritdoc />
    public void Add(AuthSession authSession) => db.AuthSessions.Add(authSession);

    /// <inheritdoc />
    public Task<AuthSession?> FindByRefreshHashAsync(string refreshHash, CancellationToken cancellationToken) =>
        db.AuthSessions.SingleOrDefaultAsync(authSession => authSession.RefreshHash == refreshHash, cancellationToken);

    /// <inheritdoc />
    public async Task<bool> TryMarkUsedAsync(Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken) =>
        await session.ExecuteAsync(
            "UPDATE identity.auth_sessions SET used_at = @now WHERE id = @sessionId AND used_at IS NULL AND revoked_at IS NULL",
            new { sessionId, now = now.UtcDateTime },
            cancellationToken) == 1;

    /// <inheritdoc />
    public Task<int> RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken) =>
        session.ExecuteAsync(
            "UPDATE identity.auth_sessions SET revoked_at = @now WHERE family_id = @familyId AND revoked_at IS NULL",
            new { familyId, now = now.UtcDateTime },
            cancellationToken);

    /// <inheritdoc />
    public Task<int> RevokeAllForUserAsync(Guid userId, Guid? exceptFamilyId, DateTimeOffset now, CancellationToken cancellationToken) =>
        session.ExecuteAsync(
            "UPDATE identity.auth_sessions SET revoked_at = @now WHERE user_id = @userId AND revoked_at IS NULL AND (@exceptFamilyId::uuid IS NULL OR family_id <> @exceptFamilyId)",
            new { userId, exceptFamilyId, now = now.UtcDateTime },
            cancellationToken);
}
