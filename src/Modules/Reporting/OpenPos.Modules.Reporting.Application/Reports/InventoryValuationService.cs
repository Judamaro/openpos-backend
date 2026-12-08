// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Reports;

/// <summary>
/// The inventory valuation (REP-05): validates the request, applies the branch scope of the caller, reads the stock levels from Inventory, the
/// variants and categories from the Catalog and the branches from the directory, and shapes the result as JSON or as a <see cref="TabularReport"/>.
/// Shared by the handler and by the export worker (<see cref="InventoryValuationDefinition"/>).
/// </summary>
/// <param name="stock">The stock levels contract of Inventory.</param>
/// <param name="catalog">The catalog.</param>
/// <param name="branches">The branch directory.</param>
/// <param name="settings">The business settings.</param>
/// <param name="branchScope">The branch scope of the caller.</param>
/// <param name="actor">The caller.</param>
/// <param name="clock">The clock.</param>
/// <param name="incompleteData">Finds the terminals with offline operations still pending (OFF-04 RN-4).</param>
public sealed class InventoryValuationService(
    IStockValuationQuery stock,
    ICatalogReader catalog,
    IBranchDirectory branches,
    IBusinessSettingsReader settings,
    IBranchScopeResolver branchScope,
    ICurrentActor actor,
    IClock clock,
    IncompleteDataService incompleteData)
{
    private const int CatalogChunk = 1000;

    private static readonly string[] Dimensions = ["variant", "category", "branch"];

    /// <summary>Validates a request and fixes its effective parameters.</summary>
    /// <param name="request">The query string.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The effective parameters or the validation / scope failure.</returns>
    public async Task<Result<InventoryValuationParameters>> ResolveAsync(InventoryValuationRequest request, CancellationToken cancellationToken)
    {
        var dimensions = ReportCatalog.Split(request.GroupBy);
        if (dimensions.Count > 1)
        {
            return ReportingErrors.TooManyDimensions();
        }

        var groupBy = dimensions.Count == 0 ? "variant" : dimensions[0];
        if (!Dimensions.Contains(groupBy))
        {
            return ReportingErrors.InvalidDimension(groupBy);
        }

        Result<IReadOnlyList<Guid>> requested = BranchSelection.Parse(request.BranchIds);
        if (requested.IsFailure)
        {
            return requested.Error;
        }

        var scope = await branchScope.ResolveAsync(actor.UserId ?? Guid.Empty, PermissionCodes.ReportsInventoryRead, cancellationToken);
        Result<BranchSelection> selection = BranchSelection.Resolve(requested.Value, scope, PermissionCodes.ReportsInventoryRead);
        if (selection.IsFailure)
        {
            return selection.Error;
        }

        return new InventoryValuationParameters(
            groupBy,
            selection.Value.BranchIds,
            request.CategoryId,
            request.IncludeZero ?? false,
            actor.Username ?? actor.UserId?.ToString() ?? string.Empty,
            selection.Value.Requested);
    }

    /// <summary>Values the stock as of now.</summary>
    /// <param name="parameters">The effective parameters.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The valuation as JSON, or a failure when the business is not set up.</returns>
    public async Task<Result<InventoryValuationResultDto>> RunAsync(InventoryValuationParameters parameters, CancellationToken cancellationToken)
    {
        var business = await settings.GetAsync(cancellationToken);
        if (business is null)
        {
            return ReportingErrors.SetupRequired();
        }

        var asOf = clock.UtcNow;
        var levels = await stock.ListAsync(parameters.BranchIds, cancellationToken);

        var variants = new Dictionary<Guid, SellableVariant>();
        foreach (var chunk in levels.Select(level => level.VariantId).Distinct().Chunk(CatalogChunk))
        {
            foreach (var (id, variant) in await catalog.GetVariantsAsync(chunk, cancellationToken))
            {
                variants[id] = variant;
            }
        }

        var categoryIds = variants.Values.Where(variant => variant.CategoryId is not null).Select(variant => variant.CategoryId!.Value).Distinct().ToArray();
        var categoryNames = categoryIds.Length == 0 ? new Dictionary<Guid, string>() : await catalog.GetCategoryNamesAsync(categoryIds, cancellationToken);
        var branchNames = (await branches.ListAsync(cancellationToken)).ToDictionary(branch => branch.Id, branch => branch.Name);

        var valued = InventoryValuationShaper.Value(levels, variants, branchNames, categoryNames, parameters.CategoryId, parameters.IncludeZero);
        var rows = InventoryValuationShaper.Rows(valued.Lines, parameters.GroupBy);
        var totals = new InventoryValuationTotals(
            InventoryValuationShaper.Quantity(valued.Lines.Sum(line => line.OnHand)),
            InventoryValuationShaper.Money(valued.Lines.Sum(line => line.Value)),
            rows.Count,
            valued.NegativeCount,
            valued.CatalogCostCount);

        // The stock is a snapshot of now, so the period ends now: every terminal with queued operations is pending against it.
        var incomplete = await incompleteData.FindAsync(parameters.BranchIds, asOf, cancellationToken);
        return new InventoryValuationResultDto(business.BaseCurrency, asOf, parameters.GroupBy, rows, totals, incomplete);
    }

    /// <summary>Shapes the valuation as a table for the CSV and PDF exporters (REP-02).</summary>
    /// <param name="parameters">The effective parameters.</param>
    /// <param name="result">The JSON result.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The tabular report.</returns>
    public async Task<Result<TabularReport>> ToTabularAsync(InventoryValuationParameters parameters, InventoryValuationResultDto result, CancellationToken cancellationToken)
    {
        var business = await settings.GetAsync(cancellationToken);
        if (business is null)
        {
            return ReportingErrors.SetupRequired();
        }

        TabularColumn Money(string title) => TabularColumn.Money(title, business.BaseCurrency, business.CurrencyMinorUnits);

        (string Key, TabularColumn Column)[] layout = parameters.GroupBy switch
        {
            "category" => [("category_name", TabularColumn.Text("Categoría")), ("variants", TabularColumn.Integer("Productos")), ("on_hand", TabularColumn.Number("Existencias")), ("value", Money("Valor"))],
            "branch" => [("branch_name", TabularColumn.Text("Sucursal")), ("variants", TabularColumn.Integer("Productos")), ("on_hand", TabularColumn.Number("Existencias")), ("value", Money("Valor"))],
            _ =>
            [
                ("branch_name", TabularColumn.Text("Sucursal")),
                ("sku", TabularColumn.Text("SKU")),
                ("name", TabularColumn.Text("Producto")),
                ("category_name", TabularColumn.Text("Categoría")),
                ("on_hand", TabularColumn.Number("Existencias")),
                ("unit_cost", Money("Costo unitario")),
                ("cost_source", TabularColumn.Text("Origen del costo")),
                ("value", Money("Valor")),
            ],
        };

        var rows = result.Data
            .Select(item => (IReadOnlyList<object?>)[.. layout.Select(entry => Raw(entry.Key, item[entry.Key]))])
            .ToList();
        var filters = new List<string> { $"agrupado por {parameters.GroupBy}" };
        if (parameters.BranchFilter is { Count: > 0 } branches)
        {
            filters.Add($"sucursal={string.Join(",", branches)}");
        }

        if (parameters.CategoryId is { } category)
        {
            filters.Add($"categoría={category}");
        }

        if (parameters.IncludeZero)
        {
            filters.Add("incluye existencias en cero");
        }

        var header = new List<KeyValuePair<string, string>>
        {
            new("Negocio", business.TradeName ?? business.LegalName),
            new("NIT", business.TaxId),
            new("Corte", result.AsOf.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture)),
            new("Filtros", string.Join(", ", filters)),
            new("Generado", clock.UtcNow.ToString("yyyy-MM-dd HH:mm 'UTC'", CultureInfo.InvariantCulture)),
            new("Usuario", parameters.RequestedBy),
        };
        IReadOnlyList<string>? notes = IncompleteDataService.Note(result.Incomplete) is { } note ? [note] : null;

        return new TabularReport(
            "Inventario valorizado",
            $"inventory-valuation_{result.AsOf:yyyyMMdd}",
            [.. layout.Select(entry => entry.Column)],
            rows,
            header,
            notes);
    }

    // Quantities and amounts travel as strings in the JSON; the file gets numbers. Text (a numeric SKU, for one) is never parsed.
    private static object? Raw(string key, object? presented) =>
        key is "on_hand" or "unit_cost" or "value" && presented is string text
            ? decimal.Parse(text, NumberStyles.Number, CultureInfo.InvariantCulture)
            : presented;
}
