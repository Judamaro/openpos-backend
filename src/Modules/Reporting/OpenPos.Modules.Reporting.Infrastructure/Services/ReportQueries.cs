// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Infrastructure.Services;

/// <summary>
/// Dapper implementation of <see cref="IReportQueries"/>. The SQL is dynamic but never built from user text: dimensions and metrics are looked up in
/// whitelists of column expressions, everything else travels as parameters.
/// </summary>
/// <param name="session">The database session.</param>
internal sealed class ReportQueries(IDbSession session) : IReportQueries
{
    private static readonly Dictionary<string, string> DimensionExpressions = new()
    {
        ["day"] = "d",
        ["week"] = "date_trunc('week', d::timestamp)::date",
        ["month"] = "date_trunc('month', d::timestamp)::date",
        ["branch"] = "branch_id",
        ["register"] = "register_id",
        ["cashier"] = "cashier_id",
        ["category"] = "category_id",
        ["variant"] = "variant_id",
        ["method"] = "method_id",
    };

    /// <inheritdoc />
    public async Task<IReadOnlyList<ReportRow>> AggregateAsync(ReportParameters parameters, bool includeDimensions, CancellationToken cancellationToken)
    {
        var dimensions = includeDimensions ? parameters.GroupBy : [];
        var (sql, metrics) = parameters.Kind == ReportKind.Payments ? BuildPayments(parameters, dimensions) : BuildSales(parameters, dimensions);
        var rows = await session.QueryAsync<dynamic>(
            sql,
            new { from = parameters.From.ToDateTime(TimeOnly.MinValue), to = parameters.To.ToDateTime(TimeOnly.MinValue), branches = parameters.BranchIds?.ToArray() },
            cancellationToken);

        var result = new List<ReportRow>();
        foreach (IDictionary<string, object> row in rows)
        {
            var dims = new Dictionary<string, string>();
            for (var index = 0; index < dimensions.Count; index++)
            {
                dims[dimensions[index]] = Convert.ToString(row["dim_" + index], System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
            }

            var values = new Dictionary<string, decimal>();
            foreach (var metric in metrics)
            {
                values[metric] = Convert.ToDecimal(row["m_" + metric], System.Globalization.CultureInfo.InvariantCulture);
            }

            result.Add(new ReportRow(dims, values, row.TryGetValue("method_name", out var name) ? name as string : null));
        }

        return result;
    }

    private static string DimensionSelect(IReadOnlyList<string> dimensions)
    {
        var select = new StringBuilder();
        for (var index = 0; index < dimensions.Count; index++)
        {
            select.Append('(').Append(DimensionExpressions[dimensions[index]]).Append(")::text AS dim_").Append(index).Append(", ");
        }

        return select.ToString();
    }

    private static string Tail(IReadOnlyList<string> dimensions)
    {
        if (dimensions.Count == 0)
        {
            return string.Empty;
        }

        var ordinals = string.Join(", ", Enumerable.Range(1, dimensions.Count));
        return $"GROUP BY {ordinals} ORDER BY {ordinals}";
    }

    private static string BasisColumn(ReportParameters parameters) => parameters.Basis == SalesBasis.SaleDate ? "sale_date" : "void_date";

    private static (string Sql, IReadOnlyList<string> Metrics) BuildSales(ReportParameters parameters, IReadOnlyList<string> dimensions)
    {
        var suffix = dimensions.Contains("variant") ? "var" : dimensions.Contains("category") ? "cat" : "ticket";
        var map = new Dictionary<string, string>
        {
            ["sales_count"] = $"COALESCE(SUM(c_{suffix}), 0)",
            ["units"] = "COALESCE(SUM(units), 0)",
            ["gross"] = "COALESCE(SUM(gross), 0)",
            ["discounts"] = "COALESCE(SUM(discounts), 0)",
            ["net"] = "COALESCE(SUM(net), 0)",
            ["tax"] = "COALESCE(SUM(tax), 0)",
            ["total"] = "COALESCE(SUM(total), 0)",
            ["cost"] = "COALESCE(SUM(cost), 0)",
            ["gross_margin"] = "COALESCE(SUM(net), 0) - COALESCE(SUM(cost), 0)",
            ["avg_ticket"] = $"COALESCE(SUM(total) / NULLIF(SUM(c_{suffix}), 0), 0)",
            ["voids_count"] = $"COALESCE(SUM(v_{suffix}), 0)",
            ["voids_amount"] = "COALESCE(SUM(v_amount), 0)",
        };
        var metrics = parameters.Metrics.Where(map.ContainsKey).ToList();
        var basis = BasisColumn(parameters);
        var sql =
            $"""
            WITH f AS (
                SELECT s.date AS d, s.branch_id, s.register_id, s.cashier_id, s.variant_id, s.category_id,
                       s.units, s.gross, s.discounts, s.net, s.tax, s.total, s.cost,
                       s.sales_count AS c_ticket, s.category_sales_count AS c_cat, s.variant_sales_count AS c_var,
                       0 AS v_ticket, 0 AS v_cat, 0 AS v_var, 0::numeric AS v_amount
                  FROM reporting.sales_daily_facts s
                 WHERE s.date >= @from AND s.date <= @to AND (@branches::uuid[] IS NULL OR s.branch_id = ANY(@branches))
                UNION ALL
                SELECT v.{basis}, v.branch_id, v.register_id, v.cashier_id, v.variant_id, v.category_id,
                       -v.units, -v.gross, -v.discounts, -v.net, -v.tax, -v.total, -v.cost,
                       -v.sales_count, -v.category_sales_count, -v.variant_sales_count,
                       v.sales_count, v.category_sales_count, v.variant_sales_count, v.total
                  FROM reporting.sales_void_facts v
                 WHERE v.{basis} >= @from AND v.{basis} <= @to AND (@branches::uuid[] IS NULL OR v.branch_id = ANY(@branches))
            )
            SELECT {DimensionSelect(dimensions)}{string.Join(", ", metrics.Select(metric => $"{map[metric]} AS m_{metric}"))}
              FROM f
            {Tail(dimensions)}
            """;
        return (sql, metrics);
    }

    private static (string Sql, IReadOnlyList<string> Metrics) BuildPayments(ReportParameters parameters, IReadOnlyList<string> dimensions)
    {
        var map = new Dictionary<string, string>
        {
            ["amount"] = "COALESCE(SUM(amount), 0)",
            ["count"] = "COALESCE(SUM(cnt), 0)",
            ["refunded_amount"] = "COALESCE(SUM(r_amount), 0)",
        };
        var metrics = parameters.Metrics.Where(map.ContainsKey).ToList();
        var basis = BasisColumn(parameters);
        var methodName = dimensions.Contains("method") ? ", max(method_name) AS method_name" : string.Empty;
        var sql =
            $"""
            WITH f AS (
                SELECT p.date AS d, p.branch_id, p.register_id, p.cashier_id, p.method_id, p.method_name, p.amount, p.payment_count AS cnt, 0::numeric AS r_amount
                  FROM reporting.payments_daily_facts p
                 WHERE p.date >= @from AND p.date <= @to AND (@branches::uuid[] IS NULL OR p.branch_id = ANY(@branches))
                UNION ALL
                SELECT v.{basis}, v.branch_id, v.register_id, v.cashier_id, v.method_id, v.method_name, -v.amount, -v.payment_count, v.amount
                  FROM reporting.payments_void_facts v
                 WHERE v.{basis} >= @from AND v.{basis} <= @to AND (@branches::uuid[] IS NULL OR v.branch_id = ANY(@branches))
            )
            SELECT {DimensionSelect(dimensions)}{string.Join(", ", metrics.Select(metric => $"{map[metric]} AS m_{metric}"))}{methodName}
              FROM f
            {Tail(dimensions)}
            """;
        return (sql, metrics);
    }
}
