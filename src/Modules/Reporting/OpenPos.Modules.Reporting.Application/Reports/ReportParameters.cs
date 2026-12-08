// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Reports;

/// <summary>
/// The effective parameters of a sales, payments or margin report, after validation and after the branch scope of the caller was applied. This is what an
/// export job stores, so the worker rebuilds exactly what the caller was allowed to see.
/// </summary>
/// <param name="Kind">Sales, payments or margin.</param>
/// <param name="From">First business day.</param>
/// <param name="To">Last business day.</param>
/// <param name="GroupBy">The dimensions (at most two).</param>
/// <param name="Metrics">The metrics.</param>
/// <param name="BranchIds">The branches to read, or null for every branch.</param>
/// <param name="Basis">The day on which voids are subtracted.</param>
/// <param name="RequestedBy">Who asked for the report (shown in the PDF heading).</param>
/// <param name="BranchFilter">The branches the caller named in <c>branch_id</c> (null for all), for the heading.</param>
public sealed record ReportParameters(
    ReportKind Kind,
    DateOnly From,
    DateOnly To,
    IReadOnlyList<string> GroupBy,
    IReadOnlyList<string> Metrics,
    IReadOnlyList<Guid>? BranchIds,
    SalesBasis Basis,
    string RequestedBy,
    IReadOnlyList<Guid>? BranchFilter)
{
    /// <summary>JSON options of the stored parameters.</summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    /// <summary>Serializes the parameters for an export job.</summary>
    /// <returns>The JSON.</returns>
    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>Reads the parameters of an export job.</summary>
    /// <param name="json">The stored JSON.</param>
    /// <returns>The parameters.</returns>
    public static ReportParameters FromJson(string json) =>
        JsonSerializer.Deserialize<ReportParameters>(json, Json) ?? throw new InvalidOperationException("The stored report parameters are empty.");
}
