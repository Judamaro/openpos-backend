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

    /// <summary>Whether another register has the ticket prefix, compared case-insensitively.</summary>
    /// <param name="prefix">The prefix to look for.</param>
    /// <param name="exceptRegisterId">Register that is ignored (the one being edited), if any.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when the prefix is taken.</returns>
    Task<bool> TicketPrefixExistsAsync(string prefix, Guid? exceptRegisterId, CancellationToken cancellationToken);
}
