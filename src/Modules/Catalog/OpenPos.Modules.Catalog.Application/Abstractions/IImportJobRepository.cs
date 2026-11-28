// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Abstractions;

/// <summary>Persistence port of import jobs.</summary>
public interface IImportJobRepository
{
    /// <summary>Starts tracking a new job.</summary>
    /// <param name="job">The job.</param>
    void Add(ImportJob job);

    /// <summary>Gets a job, tracked.</summary>
    /// <param name="id">The job id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The job, or null when it does not exist.</returns>
    Task<ImportJob?> GetAsync(Guid id, CancellationToken cancellationToken);
}
