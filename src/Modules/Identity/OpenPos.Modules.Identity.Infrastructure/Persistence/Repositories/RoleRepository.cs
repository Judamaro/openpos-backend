// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Persistence.Repositories;

/// <summary>Entity Framework Core implementation of <see cref="IRoleRepository" />.</summary>
/// <param name="db">The Identity context.</param>
/// <param name="session">The database session for the bulk statements.</param>
internal sealed class RoleRepository(IdentityDbContext db, IDbSession session) : IRoleRepository
{
    /// <inheritdoc />
    public void Add(Role role) => db.Roles.Add(role);

    /// <inheritdoc />
    public void Remove(Role role) => db.Roles.Remove(role);

    /// <inheritdoc />
    public Task<Role?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Roles.Include(role => role.Permissions).SingleOrDefaultAsync(role => role.Id == id, cancellationToken);

    /// <inheritdoc />
    public Task<Role?> GetByCodeAsync(string code, CancellationToken cancellationToken) =>
        db.Roles.Include(role => role.Permissions).SingleOrDefaultAsync(role => role.Code == code, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<Role>> GetByIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await db.Roles.Include(role => role.Permissions).Where(role => ids.Contains(role.Id)).ToListAsync(cancellationToken);

    /// <inheritdoc />
    public Task BumpPermVersionForRoleAsync(Guid roleId, CancellationToken cancellationToken) =>
        session.ExecuteAsync(
            "UPDATE identity.users SET perm_version = perm_version + 1 WHERE id IN (SELECT user_id FROM identity.user_roles WHERE role_id = @roleId)",
            new { roleId },
            cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> GetUnknownPermissionCodesAsync(IReadOnlyCollection<string> codes, CancellationToken cancellationToken)
    {
        if (codes.Count == 0)
        {
            return [];
        }

        var known = (await session.QueryAsync<string>(
            "SELECT code FROM identity.permissions WHERE code = ANY(@codes)",
            new { codes = codes.Distinct().ToArray() },
            cancellationToken)).ToHashSet(StringComparer.Ordinal);
        return codes.Where(code => !known.Contains(code)).Distinct().Order().ToList();
    }
}
