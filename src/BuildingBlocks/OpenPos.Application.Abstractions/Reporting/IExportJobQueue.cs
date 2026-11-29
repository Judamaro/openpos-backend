// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Application.Abstractions.Reporting;

/// <summary>
/// Queues an asynchronous export whose file is produced by an <see cref="IExportBundleDefinition"/> instead of a report (OSS-05). Implemented by the
/// Reporting module, which owns <c>export_jobs</c> and the worker that runs them.
/// </summary>
public interface IExportJobQueue
{
    /// <summary>Creates a pending job in the current transaction, owned by the current user.</summary>
    /// <param name="bundle">The name of the bundle definition (<c>export-all</c>).</param>
    /// <param name="parametersJson">Parameters the worker passes to the definition; erased once the job finishes.</param>
    /// <param name="fileKind">The kind of file, stored as the job format (<c>ZIP</c>).</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The identifier of the job.</returns>
    Task<Guid> EnqueueBundleAsync(string bundle, string parametersJson, string fileKind, CancellationToken cancellationToken = default);
}
