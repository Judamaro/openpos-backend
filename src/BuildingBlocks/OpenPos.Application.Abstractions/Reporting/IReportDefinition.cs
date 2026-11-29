// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Application.Abstractions.Reporting;

/// <summary>A report that the export worker can rebuild from stored parameters. Parameters are trusted: the requester was authorized when the job was created.</summary>
public interface IReportDefinition
{
    /// <summary>Gets the report name (<c>sales</c>, <c>payments</c>, <c>cash-differences</c>, ...).</summary>
    string Name { get; }

    /// <summary>Builds the tabular report from the stored parameters.</summary>
    /// <param name="parametersJson">The effective parameters stored with the job.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The report.</returns>
    Task<Result<TabularReport>> BuildAsync(string parametersJson, CancellationToken cancellationToken = default);
}
