// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Reports;

/// <summary>A sales or payments report as JSON. Money is a string with four decimals, quantities three, counters are integers.</summary>
/// <param name="Currency">The currency of the amounts.</param>
/// <param name="From">First business day.</param>
/// <param name="To">Last business day.</param>
/// <param name="Basis">The basis the voids were subtracted on.</param>
/// <param name="GroupBy">The dimensions.</param>
/// <param name="Metrics">The metrics.</param>
/// <param name="Data">One object per group: the dimension values (with <c>_name</c> for entities) and the metrics.</param>
/// <param name="Totals">The metrics over the whole range, ignoring the dimensions.</param>
/// <param name="Incomplete">The active terminals whose queued offline operations can still change the period (empty when none, always present).</param>
public sealed record ReportResultDto(
    string Currency,
    DateOnly From,
    DateOnly To,
    string Basis,
    IReadOnlyList<string> GroupBy,
    IReadOnlyList<string> Metrics,
    IReadOnlyList<IReadOnlyDictionary<string, object?>> Data,
    IReadOnlyDictionary<string, object?> Totals,
    IReadOnlyList<IncompleteDataDto> Incomplete);
