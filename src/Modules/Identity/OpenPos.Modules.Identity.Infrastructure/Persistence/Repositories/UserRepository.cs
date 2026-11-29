// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Persistence.Repositories;

/// <summary>Entity Framework Core implementation of <see cref="IUserRepository" />.</summary>
/// <param name="db">The Identity context.</param>
/// <param name="session">The database session for the read-only queries.</param>
internal sealed class UserRepository(IdentityDbContext db, IDbSession session) : IUserRepository
{
    /// <inheritdoc />
    public void Add(User user) => db.Users.Add(user);

    /// <inheritdoc />
    public Task<User?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Users.Include(user => user.Roles).SingleOrDefaultAsync(user => user.Id == id, cancellationToken);

    /// <inheritdoc />
    public Task<User?> GetByUsernameAsync(string username, CancellationToken cancellationToken) =>
        db.Users.Include(user => user.Roles).SingleOrDefaultAsync(user => user.Username == username, cancellationToken);

    /// <inheritdoc />
    public Task<bool> UsernameExistsAsync(string username, CancellationToken cancellationToken) =>
        db.Users.AnyAsync(user => user.Username == username, cancellationToken);

    /// <inheritdoc />
    public Task<bool> EmailExistsAsync(string email, Guid? exceptUserId, CancellationToken cancellationToken) =>
        db.Users.AnyAsync(user => user.Email == email && user.Id != exceptUserId, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> GetOtherPinHashesInScopeAsync(Guid exceptUserId, IReadOnlyCollection<Guid?> branchIds, CancellationToken cancellationToken)
    {
        var allBranches = branchIds.Count == 0 || branchIds.Any(branch => branch is null);
        var branches = branchIds.Where(branch => branch is not null).Select(branch => branch!.Value).ToArray();
        var hashes = await session.QueryAsync<string>(
            """
            SELECT DISTINCT u.pin_hash
              FROM identity.users u
             WHERE u.id <> @exceptUserId AND u.pin_hash IS NOT NULL AND u.status <> 'DISABLED'
               AND (@allBranches OR EXISTS (SELECT 1 FROM identity.user_roles ur
                                             WHERE ur.user_id = u.id AND (ur.branch_id IS NULL OR ur.branch_id = ANY(@branches))))
            """,
            new { exceptUserId, allBranches, branches },
            cancellationToken);
        return hashes.ToList();
    }

    /// <inheritdoc />
    public Task<bool> AnyActiveAdminAsync(CancellationToken cancellationToken) =>
        session.QuerySingleOrDefaultAsync<bool>(
            """
            SELECT EXISTS (SELECT 1 FROM identity.users u JOIN identity.user_roles ur ON ur.user_id = u.id
                            WHERE ur.role_id = @adminRole AND u.status <> 'DISABLED' AND NOT u.is_service_account)
            """,
            new { adminRole = SystemRoles.AdminId },
            cancellationToken);
}
