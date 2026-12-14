// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Abstractions;

/// <summary>Persistence port of the terminal aggregate.</summary>
public interface ITerminalRepository
{
    /// <summary>Tracks a new terminal.</summary>
    /// <param name="terminal">The terminal to insert.</param>
    void Add(Terminal terminal);

    /// <summary>The terminal (tracked), or null.</summary>
    /// <param name="id">Identifier of the terminal.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The terminal, or null when it does not exist.</returns>
    Task<Terminal?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The terminal whose device token has the hash (tracked), or null.</summary>
    /// <param name="deviceTokenHash">SHA-256 hash of the device token.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The terminal, or null when none matches.</returns>
    Task<Terminal?> FindByTokenHashAsync(string deviceTokenHash, CancellationToken cancellationToken);

    /// <summary>The active terminals of a register (tracked).</summary>
    /// <param name="registerId">Identifier of the register.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The terminals that were not revoked.</returns>
    Task<IReadOnlyList<Terminal>> ListActiveOfRegisterAsync(Guid registerId, CancellationToken cancellationToken);

    /// <summary>
    /// Takes a row lock (<c>FOR UPDATE</c>, ordered by id) on the active terminals of a register until the transaction ends. Lock order of the module:
    /// terminal rows before the register row (a push operation share-locks its terminal and then allocates a ticket number under the register lock).
    /// </summary>
    /// <param name="registerId">Identifier of the register.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the rows are locked.</returns>
    Task LockActiveOfRegisterAsync(Guid registerId, CancellationToken cancellationToken);

    /// <summary>The terminals ordered by name, not tracked.</summary>
    /// <param name="registerId">Optional register filter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The terminals.</returns>
    Task<IReadOnlyList<Terminal>> ListAsync(Guid? registerId, CancellationToken cancellationToken);
}
