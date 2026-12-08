// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Reports;

/// <summary>
/// Validates a report request, applies the branch scope of the caller (REP-01 RN-5), runs the aggregation and shapes the result as JSON or as a
/// <see cref="TabularReport"/>. Shared by the endpoints and by the export worker (<see cref="ReportDefinition"/>).
/// </summary>
/// <param name="queries">The facts queries.</param>
/// <param name="settings">The business settings.</param>
/// <param name="branchScope">The branch scope of the caller.</param>
/// <param name="branches">The branch directory.</param>
/// <param name="users">The user directory.</param>
/// <param name="catalog">The catalog.</param>
/// <param name="actor">The caller.</param>
/// <param name="clock">The clock.</param>
/// <param name="incompleteData">Finds the terminals with offline operations still pending (OFF-04 RN-4).</param>
public sealed class ReportService(
    IReportQueries queries,
    IBusinessSettingsReader settings,
    IBranchScopeResolver branchScope,
    IBranchDirectory branches,
    IUserDirectory users,
    ICatalogReader catalog,
    ICurrentActor actor,
    IClock clock,
    IncompleteDataService incompleteData)
{
    /// <summary>Validates a request and fixes its effective parameters.</summary>
    /// <param name="kind">Sales, payments or margin.</param>
    /// <param name="request">The query string.</param>
    /// <param name="permission">The permission of the report (the branch scope is resolved for it).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The effective parameters or the validation / scope failure.</returns>
    public async Task<Result<ReportParameters>> ResolveAsync(ReportKind kind, ReportRequest request, string permission, CancellationToken cancellationToken)
    {
        var dimensions = ReportCatalog.Split(request.GroupBy);
        if (dimensions.Count == 0)
        {
            dimensions = ReportCatalog.DefaultDimensions(kind);
        }

        if (dimensions.Count > ReportCatalog.MaxDimensions)
        {
            return ReportingErrors.TooManyDimensions();
        }

        foreach (var dimension in dimensions.Where(name => !ReportCatalog.DimensionsOf(kind).Contains(name)))
        {
            return ReportingErrors.InvalidDimension(dimension);
        }

        var metrics = ReportCatalog.Split(request.Metrics);
        if (metrics.Count == 0)
        {
            metrics = ReportCatalog.DefaultMetrics(kind);
        }

        foreach (var metric in metrics.Where(name => !ReportCatalog.MetricsOf(kind).Contains(name)))
        {
            return ReportingErrors.InvalidMetric(metric);
        }

        SalesBasis basis;
        if (string.IsNullOrWhiteSpace(request.Basis) || request.Basis.Equals("sale_date", StringComparison.OrdinalIgnoreCase))
        {
            basis = SalesBasis.SaleDate;
        }
        else if (request.Basis.Equals("accounting_date", StringComparison.OrdinalIgnoreCase))
        {
            basis = SalesBasis.AccountingDate;
        }
        else
        {
            return ReportingErrors.InvalidBasis();
        }

        var business = await settings.GetAsync(cancellationToken);
        if (business is null)
        {
            return ReportingErrors.SetupRequired();
        }

        var calendar = BusinessCalendar.For(business.Timezone);
        var to = request.To ?? calendar.DayOf(clock.UtcNow);
        var from = request.From ?? to.AddDays(-29);
        if (from > to)
        {
            return ReportingErrors.InvalidRange();
        }

        if (to.DayNumber - from.DayNumber + 1 > ReportCatalog.MaxDays)
        {
            return ReportingErrors.DateRangeTooLarge();
        }

        Result<IReadOnlyList<Guid>> requested = BranchSelection.Parse(request.BranchIds);
        if (requested.IsFailure)
        {
            return requested.Error;
        }

        var scope = await branchScope.ResolveAsync(actor.UserId ?? Guid.Empty, permission, cancellationToken);
        Result<BranchSelection> selection = BranchSelection.Resolve(requested.Value, scope, permission);
        if (selection.IsFailure)
        {
            return selection.Error;
        }

        return new ReportParameters(kind, from, to, dimensions, metrics, selection.Value.BranchIds, basis, actor.Username ?? actor.UserId?.ToString() ?? string.Empty, selection.Value.Requested);
    }

    /// <summary>Runs the aggregation of the effective parameters.</summary>
    /// <param name="parameters">The effective parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The report as JSON, or a failure when the business is not set up.</returns>
    public async Task<Result<ReportResultDto>> RunAsync(ReportParameters parameters, CancellationToken cancellationToken)
    {
        var business = await settings.GetAsync(cancellationToken);
        if (business is null)
        {
            return ReportingErrors.SetupRequired();
        }

        // margin_pct is computed here from net and cost of the same row, so those are always read even when they are not shown.
        var queried = parameters.Kind == ReportKind.Margin ? parameters with { Metrics = [.. parameters.Metrics.Union(["net", "cost"])] } : parameters;
        var rows = await queries.AggregateAsync(queried, true, cancellationToken);
        var total = (await queries.AggregateAsync(queried, false, cancellationToken)).FirstOrDefault();
        var names = await NamesAsync(parameters, rows, cancellationToken);

        var data = rows.Select(row =>
        {
            var item = new Dictionary<string, object?>();
            foreach (var dimension in parameters.GroupBy)
            {
                var value = row.Dimensions[dimension];
                item[dimension] = value;
                if (ReportCatalog.IsEntity(dimension))
                {
                    item[dimension + "_name"] = dimension == "method" ? row.MethodName : names.GetValueOrDefault((dimension, value));
                }
            }

            foreach (var metric in parameters.Metrics)
            {
                item[metric] = Present(metric, row.Metrics);
            }

            return (IReadOnlyDictionary<string, object?>)item;
        }).ToList();

        var totals = new Dictionary<string, object?>();
        foreach (var metric in parameters.Metrics)
        {
            totals[metric] = Present(metric, total?.Metrics ?? new Dictionary<string, decimal>());
        }

        var periodEnd = BusinessCalendar.For(business.Timezone).StartOf(parameters.To.AddDays(1));
        var incomplete = await incompleteData.FindAsync(parameters.BranchIds, periodEnd, cancellationToken);
        return new ReportResultDto(
            business.BaseCurrency,
            parameters.From,
            parameters.To,
            parameters.Basis == SalesBasis.SaleDate ? "sale_date" : "accounting_date",
            parameters.GroupBy,
            parameters.Metrics,
            data,
            totals,
            incomplete);
    }

    /// <summary>Shapes a report as a table for the CSV and PDF exporters (REP-02).</summary>
    /// <param name="parameters">The effective parameters.</param>
    /// <param name="result">The JSON result.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The tabular report.</returns>
    public async Task<Result<TabularReport>> ToTabularAsync(ReportParameters parameters, ReportResultDto result, CancellationToken cancellationToken)
    {
        var business = await settings.GetAsync(cancellationToken);
        if (business is null)
        {
            return ReportingErrors.SetupRequired();
        }

        var columns = new List<TabularColumn>();
        foreach (var dimension in parameters.GroupBy)
        {
            columns.Add(TabularColumn.Text(DimensionTitle(dimension)));
        }

        foreach (var metric in parameters.Metrics)
        {
            columns.Add(
                ReportCatalog.IsCount(metric) ? TabularColumn.Integer(MetricTitle(metric))
                : ReportCatalog.IsQuantity(metric) || ReportCatalog.IsPercent(metric) ? TabularColumn.Number(MetricTitle(metric))
                : TabularColumn.Money(MetricTitle(metric), business.BaseCurrency, business.CurrencyMinorUnits));
        }

        var rows = new List<IReadOnlyList<object?>>();
        foreach (var item in result.Data)
        {
            var cells = new List<object?>();
            foreach (var dimension in parameters.GroupBy)
            {
                cells.Add(ReportCatalog.IsEntity(dimension) ? item[dimension + "_name"] ?? item[dimension] : item[dimension]);
            }

            foreach (var metric in parameters.Metrics)
            {
                cells.Add(Raw(item[metric]));
            }

            rows.Add(cells);
        }

        var (name, title) = parameters.Kind switch
        {
            ReportKind.Sales => ("sales", "Ventas"),
            ReportKind.Margin => ("margin", "Margen"),
            _ => ("payments", "Pagos por método"),
        };
        var filters = new List<string> { $"agrupado por {string.Join(", ", parameters.GroupBy)}", $"base {result.Basis}" };
        if (parameters.BranchFilter is { Count: > 0 } branches)
        {
            filters.Add($"sucursal={string.Join(",", branches)}");
        }

        var header = new List<KeyValuePair<string, string>>
        {
            new("Negocio", business.TradeName ?? business.LegalName),
            new("NIT", business.TaxId),
            new("Rango", $"{parameters.From:yyyy-MM-dd} a {parameters.To:yyyy-MM-dd} ({business.Timezone})"),
            new("Filtros", string.Join(", ", filters)),
            new("Generado", clock.UtcNow.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture)),
            new("Usuario", parameters.RequestedBy),
        };
        IReadOnlyList<string>? notes = IncompleteDataService.Note(result.Incomplete) is { } note ? [note] : null;

        return new TabularReport(
            title,
            $"{name}_{parameters.From:yyyyMMdd}_{parameters.To:yyyyMMdd}",
            columns,
            rows,
            header,
            notes);
    }

    private static object? Present(string metric, IReadOnlyDictionary<string, decimal> values)
    {
        if (ReportCatalog.IsPercent(metric))
        {
            var net = values.GetValueOrDefault("net");
            return ReportCatalog.MarginPercent(net, net - values.GetValueOrDefault("cost"));
        }

        var value = metric == "gross_margin" && !values.ContainsKey(metric)
            ? values.GetValueOrDefault("net") - values.GetValueOrDefault("cost")
            : values.GetValueOrDefault(metric);
        return ReportCatalog.IsCount(metric)
            ? (int)value
            : ReportCatalog.IsQuantity(metric)
                ? value.ToString("F3", CultureInfo.InvariantCulture)
                : value.ToString("F4", CultureInfo.InvariantCulture);
    }

    private static object? Raw(object? presented) => presented switch
    {
        string text when decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var number) => number,
        _ => presented,
    };

    private static string DimensionTitle(string dimension) => dimension switch
    {
        "day" => "Día",
        "week" => "Semana",
        "month" => "Mes",
        "branch" => "Sucursal",
        "register" => "Caja",
        "cashier" => "Cajero",
        "category" => "Categoría",
        "variant" => "Producto",
        "method" => "Método de pago",
        _ => dimension,
    };

    private static string MetricTitle(string metric) => metric switch
    {
        "sales_count" => "Ventas",
        "units" => "Unidades",
        "gross" => "Bruto",
        "discounts" => "Descuentos",
        "net" => "Neto",
        "cost" => "Costo",
        "gross_margin" => "Margen bruto",
        "margin_pct" => "Margen %",
        "tax" => "Impuestos",
        "total" => "Total",
        "avg_ticket" => "Ticket promedio",
        "voids_count" => "Anulaciones",
        "voids_amount" => "Valor anulado",
        "amount" => "Monto",
        "count" => "Pagos",
        "refunded_amount" => "Reembolsado",
        _ => metric,
    };

    private async Task<Dictionary<(string Dimension, string Id), string>> NamesAsync(ReportParameters parameters, IReadOnlyList<ReportRow> rows, CancellationToken cancellationToken)
    {
        var names = new Dictionary<(string, string), string>();
        IEnumerable<Guid> Ids(string dimension) =>
            rows.Where(row => row.Dimensions.ContainsKey(dimension)).Select(row => Guid.Parse(row.Dimensions[dimension])).Distinct();

        if (parameters.GroupBy.Contains("branch"))
        {
            foreach (var branch in await branches.ListAsync(cancellationToken))
            {
                names[("branch", branch.Id.ToString())] = branch.Name;
            }
        }

        if (parameters.GroupBy.Contains("register"))
        {
            foreach (var id in Ids("register"))
            {
                if (await branches.GetRegisterAsync(id, cancellationToken) is { } register)
                {
                    names[("register", id.ToString())] = register.Name;
                }
            }
        }

        if (parameters.GroupBy.Contains("cashier"))
        {
            foreach (var (id, user) in await users.GetManyAsync(Ids("cashier"), cancellationToken))
            {
                names[("cashier", id.ToString())] = user.FullName;
            }
        }

        if (parameters.GroupBy.Contains("category"))
        {
            var ids = Ids("category").ToArray();
            foreach (var (id, name) in await catalog.GetCategoryNamesAsync(ids, cancellationToken))
            {
                names[("category", id.ToString())] = name;
            }

            names[("category", FactKeys.NoCategory.ToString())] = "Sin categoría";
        }

        if (parameters.GroupBy.Contains("variant"))
        {
            foreach (var (id, variant) in await catalog.GetVariantsAsync([.. Ids("variant")], cancellationToken))
            {
                names[("variant", id.ToString())] = variant.DisplayName;
            }
        }

        return names;
    }
}
