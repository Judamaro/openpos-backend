// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Persistence.Repositories;

/// <summary>EF Core implementation of <see cref="ITerminalRepository"/>.</summary>
/// <param name="db">The module DbContext.</param>
internal sealed class TerminalRepository(OrganizationDbContext db) : ITerminalRepository
{
    /// <inheritdoc />
    public void Add(Terminal terminal) => db.Terminals.Add(terminal);

    /// <inheritdoc />
    public Task<Terminal?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Terminals.SingleOrDefaultAsync(terminal => terminal.Id == id, cancellationToken);

    /// <inheritdoc />
    public Task<Terminal?> FindByTokenHashAsync(string deviceTokenHash, CancellationToken cancellationToken) =>
        db.Terminals.SingleOrDefaultAsync(terminal => terminal.DeviceTokenHash == deviceTokenHash, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<Terminal>> ListActiveOfRegisterAsync(Guid registerId, CancellationToken cancellationToken) =>
        await db.Terminals.Where(terminal => terminal.RegisterId == registerId && terminal.Status == TerminalStatus.Active).ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task LockActiveOfRegisterAsync(Guid registerId, CancellationToken cancellationToken) =>
        _ = await db.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM organization.terminals WHERE register_id = {registerId} AND status = 'ACTIVE' ORDER BY id FOR UPDATE").ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<Terminal>> ListAsync(Guid? registerId, CancellationToken cancellationToken) =>
        await db.Terminals.AsNoTracking().Where(terminal => registerId == null || terminal.RegisterId == registerId).OrderBy(terminal => terminal.Name).ToListAsync(cancellationToken);
}
