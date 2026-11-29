// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Reports;

/// <summary>Reads the facts tables with dynamic but whitelisted SQL (Dapper in the Infrastructure project).</summary>
public interface IReportQueries
{
    /// <summary>Aggregates the facts: completed rows minus void rows, grouped by the dimensions.</summary>
    /// <param name="parameters">The effective parameters.</param>
    /// <param name="includeDimensions">False to aggregate everything into a single row (the totals).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The rows ordered by the dimensions.</returns>
    Task<IReadOnlyList<ReportRow>> AggregateAsync(ReportParameters parameters, bool includeDimensions, CancellationToken cancellationToken);
}
