// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Abstractions;

/// <summary>Persistence port of the module: flushes tracked aggregates inside the request transaction.</summary>
public interface IOrganizationUnitOfWork
{
    /// <summary>Persists the tracked changes.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the changes are saved.</returns>
    Task SaveChangesAsync(CancellationToken cancellationToken);

    /// <summary>Takes a transaction-scoped advisory lock that serializes concurrent setup attempts.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the lock is held.</returns>
    Task LockSetupAsync(CancellationToken cancellationToken);
}
