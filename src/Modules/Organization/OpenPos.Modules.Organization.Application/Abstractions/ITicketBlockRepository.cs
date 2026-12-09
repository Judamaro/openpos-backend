// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Abstractions;

/// <summary>Persistence port of the ticket number blocks that revoking a terminal must close.</summary>
public interface ITicketBlockRepository
{
    /// <summary>Closes the blocks of the terminals that were neither used up nor closed.</summary>
    /// <param name="terminalIds">The revoked terminals.</param>
    /// <param name="now">The current instant.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>How many blocks were closed.</returns>
    Task<int> CloseOpenOfTerminalsAsync(IReadOnlyCollection<Guid> terminalIds, DateTimeOffset now, CancellationToken cancellationToken);
}
