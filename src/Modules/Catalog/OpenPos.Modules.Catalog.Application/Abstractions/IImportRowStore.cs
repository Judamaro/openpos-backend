// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Abstractions;

/// <summary>Persistence port of the per-row validation result of an import job (CAT-03 RN-3).</summary>
public interface IImportRowStore
{
    /// <summary>Replaces every stored row of the job with the given ones (bulk insert).</summary>
    /// <param name="jobId">The job.</param>
    /// <param name="rows">The rows.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the rows are stored.</returns>
    Task ReplaceAsync(Guid jobId, IReadOnlyList<ImportRowRecord> rows, CancellationToken cancellationToken);

    /// <summary>Deletes the rows of the job.</summary>
    /// <param name="jobId">The job.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the rows are deleted.</returns>
    Task DeleteAsync(Guid jobId, CancellationToken cancellationToken);

    /// <summary>Lists rows of a job ordered by row number.</summary>
    /// <param name="jobId">The job.</param>
    /// <param name="status">Only rows with this status, or null for all.</param>
    /// <param name="afterRow">Only rows after this row number (keyset), or null.</param>
    /// <param name="take">The maximum number of rows.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rows.</returns>
    Task<IReadOnlyList<ImportRowDto>> ListAsync(Guid jobId, string? status, int? afterRow, int take, CancellationToken cancellationToken);
}
