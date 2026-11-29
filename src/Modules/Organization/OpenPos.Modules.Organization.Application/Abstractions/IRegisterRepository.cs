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
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The registers.</returns>
    Task<IReadOnlyList<Register>> ListAsync(Guid? branchId, CancellationToken cancellationToken);
}
