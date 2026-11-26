// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Modules.Organization.Application.Abstractions;
using OpenPos.Modules.Organization.Domain;

namespace OpenPos.Modules.Organization.Infrastructure.Persistence.Repositories;

internal sealed class OrganizationUnitOfWork(OrganizationDbContext db, IDbSession session) : IOrganizationUnitOfWork
{
    /// <summary>"OPOSSETP" as a bigint: key of the setup-wizard lock.</summary>
    private const long SetupLockKey = 0x4F504F5353455450;

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    public Task LockSetupAsync(CancellationToken cancellationToken) =>
        session.ExecuteAsync("SELECT pg_advisory_xact_lock(@key)", new { key = SetupLockKey }, cancellationToken);
}

internal sealed class BusinessSettingsRepository(OrganizationDbContext db) : IBusinessSettingsRepository
{
    public Task<BusinessSettings?> GetAsync(CancellationToken cancellationToken) => db.BusinessSettings.SingleOrDefaultAsync(cancellationToken);

    public void Add(BusinessSettings settings) => db.BusinessSettings.Add(settings);
}

internal sealed class BranchRepository(OrganizationDbContext db) : IBranchRepository
{
    public void Add(Branch branch) => db.Branches.Add(branch);

    public Task<Branch?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Branches.SingleOrDefaultAsync(b => b.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Branch>> ListAsync(CancellationToken cancellationToken) =>
        await db.Branches.AsNoTracking().OrderBy(b => b.Name).ToListAsync(cancellationToken);
}

internal sealed class RegisterRepository(OrganizationDbContext db) : IRegisterRepository
{
    public void Add(Register register) => db.Registers.Add(register);

    public Task<Register?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Registers.SingleOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Register>> ListAsync(Guid? branchId, CancellationToken cancellationToken) =>
        await db.Registers.AsNoTracking().Where(r => branchId == null || r.BranchId == branchId).OrderBy(r => r.Name).ToListAsync(cancellationToken);
}

internal sealed class TerminalRepository(OrganizationDbContext db) : ITerminalRepository
{
    public void Add(Terminal terminal) => db.Terminals.Add(terminal);

    public Task<Terminal?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Terminals.SingleOrDefaultAsync(t => t.Id == id, cancellationToken);

    public Task<Terminal?> FindByTokenHashAsync(string deviceTokenHash, CancellationToken cancellationToken) =>
        db.Terminals.SingleOrDefaultAsync(t => t.DeviceTokenHash == deviceTokenHash, cancellationToken);

    public async Task<IReadOnlyList<Terminal>> ListAsync(Guid? registerId, CancellationToken cancellationToken) =>
        await db.Terminals.AsNoTracking().Where(t => registerId == null || t.RegisterId == registerId).OrderBy(t => t.Name).ToListAsync(cancellationToken);
}

internal sealed class PairingCodeRepository(OrganizationDbContext db, IDbSession session) : IPairingCodeRepository
{
    public void Add(TerminalPairingCode code) => db.TerminalPairingCodes.Add(code);

    public async Task<Guid?> TryConsumeAsync(string codeHash, DateTimeOffset now, CancellationToken cancellationToken) =>
        await session.QuerySingleOrDefaultAsync<Guid?>(
            """
            UPDATE organization.terminal_pairing_codes
               SET used_at = @now
             WHERE code_hash = @codeHash AND used_at IS NULL AND expires_at > @now
            RETURNING register_id
            """,
            new { codeHash, now = now.UtcDateTime },
            cancellationToken);
}

internal sealed class CurrencyRepository(OrganizationDbContext db) : ICurrencyRepository
{
    public Task<bool> ExistsAsync(string code, CancellationToken cancellationToken) => db.Currencies.AnyAsync(c => c.Code == code, cancellationToken);
}
