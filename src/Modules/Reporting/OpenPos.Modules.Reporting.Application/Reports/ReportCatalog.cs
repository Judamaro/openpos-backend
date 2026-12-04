// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Reports;

/// <summary>The dimensions and metrics each report accepts (REP-01 RN-1 and RN-2), with their defaults and kinds.</summary>
public static class ReportCatalog
{
    /// <summary>The most dimensions that can be combined.</summary>
    public const int MaxDimensions = 2;

    /// <summary>The longest range in days.</summary>
    public const int MaxDays = 366;

    private static readonly string[] SalesDimensions = ["day", "week", "month", "branch", "register", "cashier", "category", "variant"];

    private static readonly string[] PaymentDimensions = ["day", "week", "month", "branch", "register", "cashier", "method"];

    private static readonly string[] SalesMetrics = ["sales_count", "units", "gross", "discounts", "net", "tax", "total", "avg_ticket", "voids_count", "voids_amount"];

    private static readonly string[] MarginMetrics = ["units", "sales_count", "net", "cost", "gross_margin", "margin_pct"];

    private static readonly string[] PaymentMetrics = ["amount", "count", "refunded_amount"];

    /// <summary>The dimensions of a report.</summary>
    /// <param name="kind">The report.</param>
    /// <returns>The dimension names.</returns>
    public static IReadOnlyList<string> DimensionsOf(ReportKind kind) => kind == ReportKind.Payments ? PaymentDimensions : SalesDimensions;

    /// <summary>The metrics of a report.</summary>
    /// <param name="kind">The report.</param>
    /// <returns>The metric names.</returns>
    public static IReadOnlyList<string> MetricsOf(ReportKind kind) => kind switch { ReportKind.Sales => SalesMetrics, ReportKind.Margin => MarginMetrics, _ => PaymentMetrics };

    /// <summary>The default <c>group_by</c> of a report.</summary>
    /// <param name="kind">The report.</param>
    /// <returns>The default dimensions.</returns>
    public static IReadOnlyList<string> DefaultDimensions(ReportKind kind) => kind switch { ReportKind.Sales => ["day"], ReportKind.Margin => ["category"], _ => ["method"] };

    /// <summary>The default <c>metrics</c> of a report.</summary>
    /// <param name="kind">The report.</param>
    /// <returns>The default metrics.</returns>
    public static IReadOnlyList<string> DefaultMetrics(ReportKind kind) => kind switch
    {
        ReportKind.Sales => ["sales_count", "net", "total"],
        ReportKind.Margin => ["net", "cost", "gross_margin", "margin_pct"],
        _ => ["amount", "count"],
    };

    /// <summary>Tells whether a metric is a whole number.</summary>
    /// <param name="metric">The metric.</param>
    /// <returns>True for counters.</returns>
    public static bool IsCount(string metric) => metric is "sales_count" or "voids_count" or "count";

    /// <summary>Tells whether a metric is a quantity (three decimals).</summary>
    /// <param name="metric">The metric.</param>
    /// <returns>True for units.</returns>
    public static bool IsQuantity(string metric) => metric == "units";

    /// <summary>Tells whether a metric is a percentage (two decimals, null when it has no base).</summary>
    /// <param name="metric">The metric.</param>
    /// <returns>True for <c>margin_pct</c>.</returns>
    public static bool IsPercent(string metric) => metric == "margin_pct";

    /// <summary>The margin percentage of REP-04 RN-3: <c>gross_margin / net * 100</c>, two decimals away from zero.</summary>
    /// <param name="net">The net sales of the same row.</param>
    /// <param name="grossMargin">The gross margin (net minus cost) of the same row.</param>
    /// <returns>The percentage as a string such as <c>"35.00"</c>, or null when <paramref name="net"/> is zero.</returns>
    public static string? MarginPercent(decimal net, decimal grossMargin) =>
        net == 0m
            ? null
            : decimal.Round(grossMargin / net * 100m, 2, MidpointRounding.AwayFromZero).ToString("F2", CultureInfo.InvariantCulture);

    /// <summary>Tells whether a dimension is an entity that has a name to show.</summary>
    /// <param name="dimension">The dimension.</param>
    /// <returns>True for branch, register, cashier, category, variant and method.</returns>
    public static bool IsEntity(string dimension) => dimension is "branch" or "register" or "cashier" or "category" or "variant" or "method";

    /// <summary>Parses a comma separated list, trimming, lower-casing and dropping blanks and duplicates.</summary>
    /// <param name="value">The raw query value.</param>
    /// <returns>The distinct names in order.</returns>
    public static IReadOnlyList<string> Split(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? []
            : [.. value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(item => item.ToLowerInvariant()).Distinct()];
}
