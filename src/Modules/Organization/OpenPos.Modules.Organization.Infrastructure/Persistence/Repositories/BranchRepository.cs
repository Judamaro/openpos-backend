// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Persistence.Repositories;

/// <summary>EF Core implementation of <see cref="IBranchRepository"/>.</summary>
/// <param name="db">The module DbContext.</param>
internal sealed class BranchRepository(OrganizationDbContext db) : IBranchRepository
{
    /// <inheritdoc />
    public void Add(Branch branch) => db.Branches.Add(branch);

    /// <inheritdoc />
    public Task<Branch?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Branches.SingleOrDefaultAsync(branch => branch.Id == id, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<Branch>> ListAsync(CancellationToken cancellationToken) =>
        await db.Branches.AsNoTracking().OrderBy(branch => branch.Name).ToListAsync(cancellationToken);
}
