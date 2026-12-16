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
    public async Task<bool> TicketPrefixExistsAsync(string prefix, Guid? exceptRegisterId, CancellationToken cancellationToken) =>
        await db.Registers.AnyAsync(register => register.TicketPrefix.ToLower() == prefix.ToLower() && register.Id != exceptRegisterId, cancellationToken)
        || await db.RetiredTicketPrefixes.AnyAsync(retired => retired.Prefix.ToLower() == prefix.ToLower() && retired.RegisterId != exceptRegisterId, cancellationToken);

    /// <inheritdoc />
    public async Task RetirePrefixAsync(Guid registerId, string retiredPrefix, string adoptedPrefix, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var own = await db.RetiredTicketPrefixes.Where(retired => retired.RegisterId == registerId && retired.Prefix.ToLower() == adoptedPrefix.ToLower()).ToListAsync(cancellationToken);
        db.RetiredTicketPrefixes.RemoveRange(own);
        db.RetiredTicketPrefixes.Add(RetiredTicketPrefix.Retire(registerId, retiredPrefix, now));
    }

    /// <inheritdoc />
    public async Task LockTerminalsAsync(Guid registerId, CancellationToken cancellationToken)
    {
        var key = $"organization.register-terminals:{registerId:D}";
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);
    }

    /// <inheritdoc />
    public async Task LockAsync(Guid registerId, CancellationToken cancellationToken) =>
        _ = await db.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM organization.registers WHERE id = {registerId} FOR UPDATE").ToListAsync(cancellationToken);
}
