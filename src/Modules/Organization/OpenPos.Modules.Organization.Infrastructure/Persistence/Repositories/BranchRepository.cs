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
    public async Task<IReadOnlyList<Branch>> ListAsync(BranchStatus? status, CancellationToken cancellationToken) =>
        await db.Branches.AsNoTracking().Where(branch => status == null || branch.Status == status).OrderBy(branch => branch.Name).ToListAsync(cancellationToken);

    /// <inheritdoc />
    public Task<bool> CodeExistsAsync(string code, CancellationToken cancellationToken) =>
        db.Branches.AnyAsync(branch => branch.Code.ToLower() == code.ToLower(), cancellationToken);

    /// <inheritdoc />
    public Task<Branch?> GetMainAsync(CancellationToken cancellationToken) =>
        db.Branches.SingleOrDefaultAsync(branch => branch.IsMain, cancellationToken);

    /// <inheritdoc />
    public async Task LockAsync(Guid id, bool exclusive, CancellationToken cancellationToken) =>
        _ = await (exclusive
            ? db.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM organization.branches WHERE id = {id} FOR UPDATE")
            : db.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM organization.branches WHERE id = {id} FOR SHARE")).ToListAsync(cancellationToken);
}
