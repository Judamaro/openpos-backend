// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Application.Abstractions.Reporting;

/// <summary>An export asked for by a report handler. <see cref="ParametersJson"/> holds the effective (already authorized) parameters so a worker can rebuild the report.</summary>
/// <param name="Report">The report name, as registered by its <see cref="IReportDefinition"/>.</param>
/// <param name="Options">How to render it.</param>
/// <param name="ParametersJson">The effective report parameters as JSON.</param>
/// <param name="From">First day of the range, if the report has one.</param>
/// <param name="To">Last day of the range, if the report has one.</param>
/// <param name="Permission">The permission that allows exporting this report; <c>reports.export</c> when null (the audit export uses <c>audit.export</c>).</param>
public sealed record ReportExportRequest(string Report, ReportExportOptions Options, string ParametersJson, DateOnly? From, DateOnly? To, string? Permission = null);
