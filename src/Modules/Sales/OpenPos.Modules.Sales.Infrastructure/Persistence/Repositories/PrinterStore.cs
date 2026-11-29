// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Persistence.Repositories;

/// <summary>Persistence of the printers.</summary>
/// <param name="db">The db.</param>
internal sealed class PrinterStore(SalesDbContext db) : IPrinterRepository
{
    public Task<Printer?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Printers.SingleOrDefaultAsync(printer => printer.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Printer>> ListAsync(Guid? branchId, CancellationToken cancellationToken) =>
        await db.Printers.AsNoTracking()
            .Where(printer => branchId == null || printer.BranchId == null || printer.BranchId == branchId)
            .OrderBy(printer => printer.Name).ThenBy(printer => printer.Id)
            .ToListAsync(cancellationToken);

    public void Add(Printer printer) => db.Printers.Add(printer);

    public void Remove(Printer printer) => db.Printers.Remove(printer);
}
