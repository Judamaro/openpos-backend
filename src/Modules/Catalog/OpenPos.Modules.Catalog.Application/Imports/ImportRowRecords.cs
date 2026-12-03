// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Imports;

/// <summary>Turns an <see cref="ImportPlan"/> into the rows stored for the validation listing (CAT-03 RN-3).</summary>
public static class ImportRowRecords
{
    /// <summary>The JSON options of the stored <c>values</c> and <c>issues</c> columns.</summary>
    public static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    /// <summary>Builds one record per row of the plan.</summary>
    /// <param name="plan">The plan.</param>
    /// <returns>The records, in row order.</returns>
    public static IReadOnlyList<ImportRowRecord> From(ImportPlan plan)
    {
        var issuesByRow = plan.Issues.ToLookup(issue => issue.Row);
        var records = new List<ImportRowRecord>(plan.Rows.Count);
        foreach (var row in plan.Rows)
        {
            var issues = issuesByRow[row.Row].ToList();
            var status = issues.Any(issue => !issue.IsWarning) ? ImportRowStatuses.Error : issues.Count > 0 ? ImportRowStatuses.Warning : ImportRowStatuses.Valid;
            records.Add(new ImportRowRecord(
                row.Row,
                status,
                row.Action.ToString().ToUpperInvariant(),
                row.Sku.Length == 0 ? null : row.Sku,
                JsonSerializer.Serialize(ValuesOf(row.Values), Json),
                JsonSerializer.Serialize(issues.Select(issue => new ImportRowIssueDto(issue.Column, issue.Code, issue.Message, issue.IsWarning ? "WARNING" : "ERROR")), Json)));
        }

        return records;
    }

    private static Dictionary<string, object?> ValuesOf(ImportValues values) => new()
    {
        ["name"] = values.Name,
        ["category_id"] = values.CategoryId,
        ["barcodes"] = values.Barcodes.Select(barcode => barcode.Value).ToArray(),
        ["price"] = values.Price?.ToString("F4", CultureInfo.InvariantCulture),
        ["cost"] = values.Cost?.ToString("F4", CultureInfo.InvariantCulture),
        ["tax_profile_id"] = values.TaxProfileId,
        ["track_stock"] = values.TrackStock,
        ["sell_by"] = values.SellBy?.ToString().ToUpperInvariant(),
        ["uom"] = values.Uom,
        ["low_stock_threshold"] = values.LowStockThreshold?.ToString("F3", CultureInfo.InvariantCulture),
        ["status"] = values.Status?.ToString().ToUpperInvariant(),
    };
}
