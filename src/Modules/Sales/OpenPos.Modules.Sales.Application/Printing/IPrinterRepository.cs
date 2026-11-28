// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Printing;

/// <summary>Persistence port of the printers.</summary>
public interface IPrinterRepository
{
    /// <summary>The printer (tracked), or null.</summary>
    /// <param name="id">The id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The printer.</returns>
    Task<Printer?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The printers of a branch (and the ones of every branch), or all of them.</summary>
    /// <param name="branchId">The branch filter.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The printers.</returns>
    Task<IReadOnlyList<Printer>> ListAsync(Guid? branchId, CancellationToken cancellationToken);

    /// <summary>Adds a printer.</summary>
    /// <param name="printer">The printer.</param>
    void Add(Printer printer);

    /// <summary>Removes a printer.</summary>
    /// <param name="printer">The printer.</param>
    void Remove(Printer printer);
}
