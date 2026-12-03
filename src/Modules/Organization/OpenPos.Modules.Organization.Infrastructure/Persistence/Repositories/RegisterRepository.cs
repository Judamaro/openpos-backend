// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Persistence.Repositories;

/// <summary>EF Core implementation of <see cref="IRegisterRepository"/>.</summary>
/// <param name="db">The module DbContext.</param>
internal sealed class RegisterRepository(OrganizationDbContext db) : IRegisterRepository
{
    /// <inheritdoc />
    public void Add(Register register) => db.Registers.Add(register);

    /// <inheritdoc />
    public Task<Register?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Registers.SingleOrDefaultAsync(register => register.Id == id, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<Register>> ListAsync(Guid? branchId, RegisterStatus? status, CancellationToken cancellationToken) =>
        await db.Registers.AsNoTracking()
            .Where(register => (branchId == null || register.BranchId == branchId) && (status == null || register.Status == status))
            .OrderBy(register => register.Name)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public Task<bool> HasActiveInBranchAsync(Guid branchId, CancellationToken cancellationToken) =>
        db.Registers.AnyAsync(register => register.BranchId == branchId && register.Status == RegisterStatus.Active, cancellationToken);

    /// <inheritdoc />
    public Task<bool> CodeExistsAsync(Guid branchId, string code, CancellationToken cancellationToken) =>
        db.Registers.AnyAsync(register => register.BranchId == branchId && register.Code.ToLower() == code.ToLower(), cancellationToken);

    /// <inheritdoc />
    public Task<bool> TicketPrefixExistsAsync(string prefix, Guid? exceptRegisterId, CancellationToken cancellationToken) =>
        db.Registers.AnyAsync(register => register.TicketPrefix.ToLower() == prefix.ToLower() && register.Id != exceptRegisterId, cancellationToken);
}
