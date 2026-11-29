// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Application.Abstractions;

/// <summary>Persistence port of the module: flushes tracked aggregates inside the request transaction.</summary>
public interface IIdentityUnitOfWork
{
    /// <summary>Flushes the tracked changes.</summary>
    /// <param name="cancellationToken">Cancels the operation.</param>
    /// <returns>A task that completes when the changes were written.</returns>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
