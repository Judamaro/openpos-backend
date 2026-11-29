// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Application.Abstractions.Reporting;

/// <summary>A file produced by the export worker that is not a tabular report (the OSS-05 full export). Parameters are trusted: the requester was authorized when the job was queued.</summary>
public interface IExportBundleDefinition
{
    /// <summary>Gets the bundle name (<c>export-all</c>).</summary>
    string Name { get; }

    /// <summary>Builds the file.</summary>
    /// <param name="parametersJson">The parameters stored with the job.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The file and the number of records it holds.</returns>
    Task<ExportBundle> BuildAsync(string parametersJson, CancellationToken cancellationToken = default);
}
