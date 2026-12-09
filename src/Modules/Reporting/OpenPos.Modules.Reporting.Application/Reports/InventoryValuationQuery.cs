// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Reports;

/// <summary>The query string of GET /reports/inventory-valuation (REP-05).</summary>
/// <param name="BranchIds">The raw <c>branch_id</c> values: repeated, <c>all</c> or none (all the branches of the caller).</param>
/// <param name="CategoryId">Restricts the report to one category.</param>
/// <param name="GroupBy"><c>variant</c> (default), <c>category</c> or <c>branch</c>; only one.</param>
/// <param name="IncludeZero">True to keep the rows with nothing on hand (default false).</param>
/// <param name="Format"><c>json</c> (default), <c>csv</c> or <c>pdf</c>.</param>
/// <param name="Delimiter">The CSV delimiter: comma, semicolon, tab or pipe.</param>
/// <param name="PageSize">The PDF paper: a4 or letter.</param>
public sealed record InventoryValuationRequest(IReadOnlyList<string>? BranchIds, Guid? CategoryId, string? GroupBy, bool? IncludeZero, string? Format, string? Delimiter, string? PageSize);

/// <summary>GET /reports/inventory-valuation (REP-05). Exporting also needs <c>reports.export</c> (REP-02) and is audited.</summary>
/// <param name="Request">The query string.</param>
[Audited(PermissionCodes.ReportsExport)]
public sealed record InventoryValuationQuery(InventoryValuationRequest Request) : IQuery<InventoryValuationResponse>;

/// <summary>The result of the inventory valuation endpoint: JSON, a file, or the export job that will produce the file.</summary>
/// <param name="Body">The JSON body, when no export was asked for.</param>
/// <param name="File">The file of a synchronous export.</param>
/// <param name="JobId">The job of an asynchronous export (HTTP 202).</param>
public sealed record InventoryValuationResponse(InventoryValuationResultDto? Body, ExportedFile? File, Guid? JobId);

/// <summary>The inventory valuation as JSON. Money is a string with four decimals, quantities three.</summary>
/// <param name="Currency">The currency of the amounts.</param>
/// <param name="AsOf">The instant of the snapshot (UTC).</param>
/// <param name="GroupBy">The dimension: variant, category or branch.</param>
/// <param name="Data">One object per row (the keys depend on the dimension).</param>
/// <param name="Totals">The totals of the whole report.</param>
/// <param name="Incomplete">The active terminals with offline operations still pending: the stock they will move is not in these figures (empty when none).</param>
public sealed record InventoryValuationResultDto(
    string Currency,
    DateTimeOffset AsOf,
    string GroupBy,
    IReadOnlyList<IReadOnlyDictionary<string, object?>> Data,
    InventoryValuationTotals Totals,
    IReadOnlyList<IncompleteDataDto> Incomplete);

/// <summary>The totals of the inventory valuation.</summary>
/// <param name="OnHand">The units on hand (negative stock included as it is).</param>
/// <param name="Value">The value of the stock.</param>
/// <param name="Rows">The rows of <c>data</c>.</param>
/// <param name="NegativeCount">The stock levels with negative on hand (valued 0).</param>
/// <param name="CatalogCostCount">The stock levels valued with the catalog cost because they have no average cost.</param>
public sealed record InventoryValuationTotals(string OnHand, string Value, int Rows, int NegativeCount, int CatalogCostCount);

/// <summary>
/// The effective parameters of an inventory valuation, after validation and after the branch scope of the caller was applied. This is what an export
/// job stores, so the worker rebuilds exactly what the caller was allowed to see.
/// </summary>
/// <param name="GroupBy">variant, category or branch.</param>
/// <param name="BranchIds">The branches to read, or null for every branch.</param>
/// <param name="CategoryId">The category to keep, or null.</param>
/// <param name="IncludeZero">Whether rows with nothing on hand are kept.</param>
/// <param name="RequestedBy">Who asked for the report (shown in the PDF heading).</param>
/// <param name="BranchFilter">The branches the caller named in <c>branch_id</c> (null for all), for the heading.</param>
public sealed record InventoryValuationParameters(string GroupBy, IReadOnlyList<Guid>? BranchIds, Guid? CategoryId, bool IncludeZero, string RequestedBy, IReadOnlyList<Guid>? BranchFilter)
{
    /// <summary>Serializes the parameters for an export job.</summary>
    /// <returns>The JSON.</returns>
    public string ToJson() => JsonSerializer.Serialize(this, ReportParameters.Json);

    /// <summary>Reads the parameters of an export job.</summary>
    /// <param name="json">The stored JSON.</param>
    /// <returns>The parameters.</returns>
    public static InventoryValuationParameters FromJson(string json) =>
        JsonSerializer.Deserialize<InventoryValuationParameters>(json, ReportParameters.Json) ?? throw new InvalidOperationException("The stored report parameters are empty.");
}
