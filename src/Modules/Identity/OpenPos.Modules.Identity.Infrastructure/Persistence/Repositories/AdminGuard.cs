// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Persistence.Repositories;

/// <summary>Serializes changes to administrators with a transaction-scoped advisory lock.</summary>
/// <param name="session">The database session.</param>
internal sealed class AdminGuard(IDbSession session) : IAdminGuard
{
    /// <summary>"OPOSADMN" as a bigint: key of the lock that serializes changes to administrators.</summary>
    private const long LockKey = 0x4F504F5341444D4E;

    /// <inheritdoc />
    public Task LockAsync(CancellationToken cancellationToken) =>
        session.ExecuteAsync("SELECT pg_advisory_xact_lock(@key)", new { key = LockKey }, cancellationToken);

    /// <inheritdoc />
    public async Task<int> CountOtherActiveAdminsAsync(Guid exceptUserId, CancellationToken cancellationToken) =>
        await session.QuerySingleOrDefaultAsync<int>(
            """
            SELECT count(DISTINCT u.id)::int
              FROM identity.users u JOIN identity.user_roles ur ON ur.user_id = u.id
             WHERE ur.role_id = @adminRole AND u.status <> 'DISABLED' AND NOT u.is_service_account AND u.id <> @exceptUserId
            """,
            new { adminRole = SystemRoles.AdminId, exceptUserId },
            cancellationToken);
}
