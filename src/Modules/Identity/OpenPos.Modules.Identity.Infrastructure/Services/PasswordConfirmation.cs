// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Services;

/// <summary>Verifies the Argon2id password of an active, interactive user against <c>identity.users</c>.</summary>
/// <param name="session">The database session.</param>
/// <param name="hasher">The password hasher.</param>
internal sealed class PasswordConfirmation(IDbSession session, IPasswordHasher hasher) : IPasswordConfirmation
{
    /// <inheritdoc />
    public async Task<bool> VerifyAsync(Guid userId, string password, CancellationToken cancellationToken = default)
    {
        var hash = await session.QuerySingleOrDefaultAsync<string>(
            "SELECT password_hash FROM identity.users WHERE id = @userId AND is_service_account = false AND status <> 'DISABLED'",
            new { userId },
            cancellationToken);
        return hash is not null && hasher.Verify(password, hash);
    }
}
