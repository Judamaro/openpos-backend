// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Services;

/// <summary>Dapper implementation of <see cref="IOfflineUserDirectory"/>: the permissions are those a login in the branch would resolve (the roles of that branch or of every branch).</summary>
/// <param name="session">The database session.</param>
internal sealed class OfflineUserDirectory(IDbSession session) : IOfflineUserDirectory
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<OfflineUser>> ListAsync(Guid branchId, IReadOnlyCollection<string> requiredPermissions, CancellationToken cancellationToken = default)
    {
        var rows = await session.QueryAsync<Row>(
            """
            SELECT u.id, u.username, u.full_name, u.pin_hash, p.permission_code
              FROM identity.users u
              JOIN (SELECT DISTINCT ur.user_id, rp.permission_code
                      FROM identity.user_roles ur JOIN identity.role_permissions rp ON rp.role_id = ur.role_id
                     WHERE ur.branch_id IS NULL OR ur.branch_id = @branchId) p ON p.user_id = u.id
             WHERE u.status <> 'DISABLED' AND NOT u.is_service_account AND u.pin_hash IS NOT NULL AND u.pin_hash <> ''
               AND (u.locked_until IS NULL OR u.locked_until <= now())
               AND EXISTS (SELECT 1
                             FROM identity.user_roles ur2 JOIN identity.role_permissions rp2 ON rp2.role_id = ur2.role_id
                            WHERE ur2.user_id = u.id AND (ur2.branch_id IS NULL OR ur2.branch_id = @branchId) AND rp2.permission_code = ANY(@required))
             ORDER BY u.username, p.permission_code
            """,
            new { branchId, required = requiredPermissions.ToArray() },
            cancellationToken);
        return [.. rows
            .GroupBy(row => row.Id)
            .Select(group =>
            {
                var first = group.First();
                return new OfflineUser(first.Id, first.Username, first.FullName, first.PinHash, [.. group.Select(row => row.PermissionCode).Order(StringComparer.Ordinal)]);
            })];
    }

    private sealed class Row
    {
        public Guid Id { get; set; }

        public string Username { get; set; } = string.Empty;

        public string FullName { get; set; } = string.Empty;

        public string PinHash { get; set; } = string.Empty;

        public string PermissionCode { get; set; } = string.Empty;
    }
}
