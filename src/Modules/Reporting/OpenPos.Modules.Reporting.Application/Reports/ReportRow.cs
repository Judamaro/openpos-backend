// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Reports;

/// <summary>One aggregated row of a report as the database returns it.</summary>
/// <param name="Dimensions">The value of each requested dimension (ISO date for the date dimensions, id for the entities).</param>
/// <param name="Metrics">The value of each requested metric.</param>
/// <param name="MethodName">The payment method name when grouping by method.</param>
public sealed record ReportRow(IReadOnlyDictionary<string, string> Dimensions, IReadOnlyDictionary<string, decimal> Metrics, string? MethodName);
