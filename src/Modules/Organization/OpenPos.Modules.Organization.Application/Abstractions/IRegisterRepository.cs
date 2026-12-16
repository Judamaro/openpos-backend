// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Abstractions;

/// <summary>Persistence port of the register aggregate.</summary>
public interface IRegisterRepository
{
    /// <summary>Tracks a new register.</summary>
    /// <param name="register">The register to insert.</param>
    void Add(Register register);

    /// <summary>The register (tracked), or null.</summary>
    /// <param name="id">Identifier of the register.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The register, or null when it does not exist.</returns>
    Task<Register?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>The registers ordered by name, not tracked.</summary>
    /// <param name="branchId">Optional branch filter.</param>
    /// <param name="status">Optional status filter.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The registers.</returns>
    Task<IReadOnlyList<Register>> ListAsync(Guid? branchId, RegisterStatus? status, CancellationToken cancellationToken);

    /// <summary>Whether the branch has an active register.</summary>
    /// <param name="branchId">Identifier of the branch.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when at least one register of the branch is active.</returns>
    Task<bool> HasActiveInBranchAsync(Guid branchId, CancellationToken cancellationToken);

    /// <summary>Whether a register of the branch has the code, compared case-insensitively.</summary>
    /// <param name="branchId">Identifier of the branch.</param>
    /// <param name="code">The code to look for.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when the code is taken within the branch.</returns>
    Task<bool> CodeExistsAsync(Guid branchId, string code, CancellationToken cancellationToken);

    /// <summary>Whether another register uses the ticket prefix or retired it, compared case-insensitively.</summary>
    /// <param name="prefix">The prefix to look for.</param>
    /// <param name="exceptRegisterId">Register that is ignored (the one being edited), if any.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when the prefix is taken.</returns>
    Task<bool> TicketPrefixExistsAsync(string prefix, Guid? exceptRegisterId, CancellationToken cancellationToken);

    /// <summary>Remembers that the register stopped using the prefix, and forgets the retirement of the prefix it takes back.</summary>
    /// <param name="registerId">The register.</param>
    /// <param name="retiredPrefix">The prefix it stopped using.</param>
    /// <param name="adoptedPrefix">The prefix it now uses (its own retired record for it is removed).</param>
    /// <param name="now">Current instant.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the changes are tracked.</returns>
    Task RetirePrefixAsync(Guid registerId, string retiredPrefix, string adoptedPrefix, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Takes the transaction-scoped advisory lock <c>organization.register-terminals:{registerId}</c>, which serializes the pairing of a terminal to the register
    /// with the deactivation of the register: the first lock in the order advisory lock, terminal rows, register row.
    /// </summary>
    /// <param name="registerId">The register.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the lock is held.</returns>
    Task LockTerminalsAsync(Guid registerId, CancellationToken cancellationToken);

    /// <summary>Takes a row lock on the register (<c>FOR UPDATE</c>) until the transaction ends, so cash sessions cannot be opened meanwhile.</summary>
    /// <param name="registerId">The register.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the lock is held.</returns>
    Task LockAsync(Guid registerId, CancellationToken cancellationToken);
}
