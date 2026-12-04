// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Imports;

/// <summary>What applying an import row does.</summary>
public enum RowAction
{
    /// <summary>The row creates a product.</summary>
    Create,

    /// <summary>The row updates an existing product.</summary>
    Update,

    /// <summary>The row matches the catalog; nothing changes.</summary>
    Unchanged,

    /// <summary>The row has errors and is skipped.</summary>
    Invalid,
}

/// <summary>A category the import will create, in creation order (parents first).</summary>
/// <param name="Id">The id the category will get.</param>
/// <param name="ParentId">The parent category, or null for a root.</param>
/// <param name="Name">The name.</param>
public sealed record PlannedCategory(Guid Id, Guid? ParentId, string Name);

/// <summary>Values read from the file; a null means the column was absent or the cell empty ("leave unchanged" on update, default on create).</summary>
/// <param name="Name">The product name.</param>
/// <param name="CategoryId">The category, or null.</param>
/// <param name="Barcodes">The barcodes of the row.</param>
/// <param name="Price">The selling price.</param>
/// <param name="Cost">The cost.</param>
/// <param name="TaxProfileId">The tax profile.</param>
/// <param name="TrackStock">Whether the stock is tracked.</param>
/// <param name="SellBy">Whether the item is sold by unit or by weight.</param>
/// <param name="Uom">The unit of measure.</param>
/// <param name="LowStockThreshold">The low-stock threshold.</param>
/// <param name="Status">The lifecycle status.</param>
public sealed record ImportValues(
    string? Name,
    Guid? CategoryId,
    IReadOnlyList<Barcode> Barcodes,
    decimal? Price,
    decimal? Cost,
    Guid? TaxProfileId,
    bool? TrackStock,
    SellBy? SellBy,
    string? Uom,
    decimal? LowStockThreshold,
    ItemStatus? Status);

/// <summary>What the import will do with one row of the file.</summary>
/// <param name="Row">The row number in the file.</param>
/// <param name="Action">The action.</param>
/// <param name="Sku">The SKU of the row.</param>
/// <param name="Existing">The current catalog state of the SKU, or null for a new one.</param>
/// <param name="Values">The values read from the file.</param>
public sealed record PlannedRow(int Row, RowAction Action, string Sku, ExistingVariant? Existing, ImportValues Values);

/// <summary>The outcome of planning an import.</summary>
/// <param name="Rows">What happens to each row.</param>
/// <param name="Issues">The errors and warnings found.</param>
/// <param name="CategoriesToCreate">The categories to create, parents first.</param>
/// <param name="Counts">The counters of the plan.</param>
public sealed record ImportPlan(IReadOnlyList<PlannedRow> Rows, IReadOnlyList<CsvIssue> Issues, IReadOnlyList<PlannedCategory> CategoriesToCreate, ImportCounts Counts);

/// <summary>
/// Validates a parsed CSV against the current catalog and decides, row by row, what applying it would do (CAT-03). Pure planning: it writes
/// nothing. Validation and application both call it, so applying always acts on the catalog as it is at that moment.
/// </summary>
/// <param name="lookups">The reads of the catalog state.</param>
internal sealed class ProductImportPlanner(IProductImportLookups lookups)
{
    /// <summary>The columns of the CSV format, in export order.</summary>
    public static readonly IReadOnlyList<string> Columns =
        ["sku", "name", "category_path", "barcode", "price", "cost", "tax_profile", "track_stock", "sell_by", "uom", "low_stock_threshold", "status", "options"];

    /// <summary>Plans an import.</summary>
    /// <param name="document">The parsed file.</param>
    /// <param name="mode">The import mode.</param>
    /// <param name="options">The import options.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The plan.</returns>
    public async Task<ImportPlan> PlanAsync(CsvDocument document, ImportMode mode, ImportOptions options, CancellationToken cancellationToken)
    {
        var header = document.Header.ToHashSet(StringComparer.Ordinal);
        var issues = new List<CsvIssue>();
        foreach (var unknown in document.Header.Where(column => !Columns.Contains(column)))
        {
            issues.Add(new CsvIssue(1, unknown, "UNKNOWN_COLUMN_IGNORED", $"The column '{unknown}' is not part of the format and was ignored", true));
        }

        var skus = document.Rows.Select(csvRow => Cell(csvRow, "sku")).Where(sku => sku.Length > 0).Select(sku => sku.ToLowerInvariant()).Distinct().ToList();
        var existing = new Dictionary<string, ExistingVariant>(StringComparer.OrdinalIgnoreCase);
        foreach (var chunk in skus.Chunk(5000))
        {
            foreach (var (key, value) in await lookups.GetBySkusAsync(chunk, cancellationToken))
            {
                existing[key] = value;
            }
        }

        var codes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in document.Rows)
        {
            foreach (var code in SplitBarcodes(Cell(row, "barcode")))
            {
                codes.Add(code);
            }
        }

        var owners = new Dictionary<string, BarcodeOwner>(StringComparer.Ordinal);
        foreach (var chunk in codes.Chunk(5000))
        {
            foreach (var owner in await lookups.GetBarcodeOwnersAsync(chunk, cancellationToken))
            {
                owners[owner.Code] = owner;
            }
        }

        var profiles = await lookups.GetTaxProfileIdsByNameAsync(cancellationToken);
        var tree = new CategoryTree(await lookups.GetCategoriesAsync(cancellationToken));
        var created = new List<PlannedCategory>();

        var seenSkus = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var barcodeInFile = new Dictionary<string, string>(StringComparer.Ordinal);
        var rows = new List<PlannedRow>();
        int errorRows = 0, warningRows = 0, createCount = 0, updateCount = 0, unchangedCount = 0;

        foreach (var row in document.Rows)
        {
            var rowIssues = new List<CsvIssue>();
            void Error(string column, string code, string message) => rowIssues.Add(new CsvIssue(row.RowNumber, column, code, message, false));
            void Warn(string column, string code, string message) => rowIssues.Add(new CsvIssue(row.RowNumber, column, code, message, true));

            var sku = Cell(row, "sku");
            if (Present(row, header, "options") is { } optionsCell)
            {
                Error("options", "OPTIONS_NOT_SUPPORTED", $"The import does not create options or variants ('{optionsCell}'); define them with PUT /products/{{id}}/options and POST /products/{{id}}/variants");
            }

            ExistingVariant? current = null;
            if (sku.Length == 0)
            {
                Error("sku", "MISSING_REQUIRED", "The sku is required");
            }
            else if (sku.Length > Sku.MaxLength)
            {
                Error("sku", "INVALID_VALUE", $"The sku has more than {Sku.MaxLength} characters");
            }
            else if (!seenSkus.Add(sku))
            {
                Error("sku", "DUPLICATE_SKU_IN_FILE", $"The sku {sku} appears more than once in the file");
            }
            else
            {
                existing.TryGetValue(sku, out current);
                if (current is null && mode == ImportMode.UpdateOnly)
                {
                    Error("sku", "SKU_NOT_FOUND", $"The sku {sku} does not exist");
                }
                else if (current is not null && mode == ImportMode.CreateOnly)
                {
                    Error("sku", "SKU_EXISTS", $"The sku {sku} already exists");
                }
            }

            var isCreate = current is null;

            string? name = Present(row, header, "name");
            if (isCreate && string.IsNullOrEmpty(name))
            {
                Error("name", "MISSING_REQUIRED", "The name is required to create a product");
            }
            else if (name is { Length: > 200 })
            {
                Error("name", "INVALID_VALUE", "The name has more than 200 characters");
            }

            var price = Decimal(row, header, "price", 4, Error);
            if (isCreate && price is null && !HasError(rowIssues, "price"))
            {
                Error("price", "MISSING_REQUIRED", "The price is required to create a product");
            }

            var cost = Decimal(row, header, "cost", 4, Error);
            var low = Decimal(row, header, "low_stock_threshold", 3, Error);
            var trackStock = Bool(row, header, "track_stock", Error);
            var sellBy = Enum(row, header, "sell_by", Error, text => text switch { "UNIT" => SellBy.Unit, "WEIGHT" => SellBy.Weight, _ => (SellBy?)null });
            var status = Enum(row, header, "status", Error, text => text switch { "ACTIVE" => ItemStatus.Active, "ARCHIVED" => ItemStatus.Archived, _ => (ItemStatus?)null });
            var uom = Present(row, header, "uom");

            Guid? taxProfile = null;
            if (Present(row, header, "tax_profile") is { Length: > 0 } profileName)
            {
                if (profiles.TryGetValue(profileName.ToLowerInvariant(), out var profileId))
                {
                    taxProfile = profileId;
                }
                else
                {
                    Error("tax_profile", "UNKNOWN_TAX_PROFILE", $"The tax profile '{profileName}' does not exist");
                }
            }

            var barcodes = new List<Barcode>();
            foreach (var code in SplitBarcodes(Present(row, header, "barcode") ?? string.Empty))
            {
                var parsed = Barcode.Create(code);
                if (parsed.IsFailure)
                {
                    Error("barcode", parsed.Error.Code == ErrorCodes.BarcodeChecksumInvalid ? "BARCODE_CHECKSUM_INVALID" : "INVALID_VALUE", $"{code}: {parsed.Error.Detail ?? parsed.Error.Message}");
                    continue;
                }

                if (owners.TryGetValue(code, out var owner) && !string.Equals(owner.Sku, sku, StringComparison.OrdinalIgnoreCase))
                {
                    Error("barcode", "BARCODE_TAKEN", $"The barcode {code} already belongs to SKU {owner.Sku}");
                }
                else if (barcodeInFile.TryGetValue(code, out var other) && !string.Equals(other, sku, StringComparison.OrdinalIgnoreCase))
                {
                    Error("barcode", "BARCODE_TAKEN", $"The barcode {code} is used by SKU {other} in the same file");
                }
                else
                {
                    barcodes.Add(parsed.Value);
                }
            }

            Guid? categoryId = null;
            var newCategories = new List<PlannedCategory>();
            if (Present(row, header, "category_path") is { Length: > 0 } path)
            {
                var segments = path.Split('>', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                var (matchedId, matched) = tree.Resolve(segments);
                if (segments.Length == 0)
                {
                    Error("category_path", "UNKNOWN_CATEGORY", "The category path is empty");
                }
                else if (matched == segments.Length)
                {
                    categoryId = matchedId;
                }
                else if (!options.CreateMissingCategories)
                {
                    Error("category_path", "UNKNOWN_CATEGORY", $"The category '{path}' does not exist");
                }
                else if (segments.Length > CategoryTree.MaxDepth)
                {
                    Error("category_path", "CATEGORY_DEPTH_EXCEEDED", $"Categories can have at most {CategoryTree.MaxDepth} levels");
                }
                else
                {
                    var parent = matchedId;
                    for (var i = matched; i < segments.Length; i++)
                    {
                        var planned = new PlannedCategory(Guid.CreateVersion7(), parent, segments[i]);
                        newCategories.Add(planned);
                        parent = planned.Id;
                    }

                    categoryId = parent;
                    Warn("category_path", "CATEGORY_WILL_BE_CREATED", $"The category '{path}' will be created");
                }
            }

            var values = new ImportValues(name, categoryId, barcodes, price, cost, taxProfile, trackStock, sellBy, uom, low, status);

            if (!rowIssues.Any(issue => !issue.IsWarning))
            {
                // Domain rules (uom/sell_by combination, zero price, money limits) are checked with the real domain types.
                foreach (var failure in DomainChecks(values, current, isCreate))
                {
                    Error(failure.Column, failure.Code, failure.Message);
                }
            }

            var hasError = rowIssues.Any(issue => !issue.IsWarning);
            RowAction action;
            if (hasError)
            {
                action = RowAction.Invalid;
                errorRows++;
            }
            else
            {
                foreach (var category in newCategories)
                {
                    created.Add(category);
                    tree.Add(new CategoryRef(category.Id, category.ParentId, category.Name));
                }

                foreach (var barcode in barcodes)
                {
                    barcodeInFile[barcode.Value] = sku;
                }

                action = isCreate ? RowAction.Create : IsUnchanged(values, current!, tree) ? RowAction.Unchanged : RowAction.Update;
                createCount += action == RowAction.Create ? 1 : 0;
                updateCount += action == RowAction.Update ? 1 : 0;
                unchangedCount += action == RowAction.Unchanged ? 1 : 0;
            }

            if (rowIssues.Any(issue => issue.IsWarning))
            {
                warningRows++;
            }

            issues.AddRange(rowIssues);
            rows.Add(new PlannedRow(row.RowNumber, action, sku, current, values));
        }

        var total = document.Rows.Count;
        return new ImportPlan(rows, issues, created, new ImportCounts(total, total - errorRows, errorRows, warningRows, createCount, updateCount, unchangedCount));
    }

    private static IEnumerable<CsvIssue> DomainChecks(ImportValues values, ExistingVariant? current, bool isCreate)
    {
        var sellBy = values.SellBy ?? current?.SellBy ?? SellBy.Unit;
        var uom = values.Uom ?? (values.SellBy is null && current is not null ? current.Uom : sellBy == SellBy.Weight ? "kg" : "unit");
        var product = Product.Create(new ProductDraft(null, null, values.Name ?? current?.Name ?? "-", null, null, null, true, sellBy, uom, current?.AllowZeroPrice ?? false, false, false, null));
        if (product.IsFailure)
        {
            yield return new CsvIssue(0, product.Error.Errors?.FirstOrDefault()?.Field ?? "uom", "INVALID_VALUE", product.Error.Errors?.FirstOrDefault()?.Message ?? product.Error.Message, false);
        }

        var price = values.Price ?? current?.Price ?? 0m;
        var money = ProductVariant.ValidateMoney(price, values.Cost ?? current?.Cost ?? 0m, current?.AllowZeroPrice ?? false);
        if (money.IsFailure && (values.Price is not null || isCreate))
        {
            var code = money.Error.Code == ErrorCodes.ZeroPriceNotAllowed ? "ZERO_PRICE_NOT_ALLOWED" : "INVALID_VALUE";
            yield return new CsvIssue(0, money.Error.Errors?.FirstOrDefault()?.Field ?? "price", code, money.Error.Detail ?? money.Error.Errors?.FirstOrDefault()?.Message ?? money.Error.Message, false);
        }
    }

    private static bool IsUnchanged(ImportValues values, ExistingVariant existing, CategoryTree tree)
    {
        _ = tree;
        return (values.Name is null || values.Name == existing.Name)
            && (values.CategoryId is null || values.CategoryId == existing.CategoryId)
            && values.Barcodes.All(barcode => existing.Barcodes.Contains(barcode.Value))
            && (values.Price is null || values.Price == existing.Price)
            && (values.Cost is null || values.Cost == existing.Cost)
            && (values.TaxProfileId is null || values.TaxProfileId == existing.TaxProfileId)
            && (values.TrackStock is null || values.TrackStock == existing.TrackStock)
            && (values.SellBy is null || values.SellBy == existing.SellBy)
            && (values.Uom is null || values.Uom == existing.Uom)
            && (values.LowStockThreshold is null || values.LowStockThreshold == existing.LowStockThreshold)
            && (values.Status is null || values.Status == existing.Status);
    }

    private static bool HasError(List<CsvIssue> issues, string column) => issues.Any(issue => !issue.IsWarning && issue.Column == column);

    private static string Cell(CsvRow row, string column) => row.Values.TryGetValue(column, out var value) ? value.Trim() : string.Empty;

    private static string? Present(CsvRow row, HashSet<string> header, string column) =>
        header.Contains(column) && Cell(row, column) is { Length: > 0 } value ? value : null;

    private static IEnumerable<string> SplitBarcodes(string cell) =>
        cell.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    private static decimal? Decimal(CsvRow row, HashSet<string> header, string column, int scale, Action<string, string, string> error)
    {
        if (Present(row, header, column) is not { } text)
        {
            return null;
        }

        if (!decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) || decimal.Round(value, scale) != value)
        {
            error(column, "INVALID_DECIMAL", $"'{text}' is not a decimal number with at most {scale} decimals (use a point as the decimal separator)");
            return null;
        }

        return value;
    }

    private static bool? Bool(CsvRow row, HashSet<string> header, string column, Action<string, string, string> error)
    {
        if (Present(row, header, column) is not { } text)
        {
            return null;
        }

        switch (text.ToLowerInvariant())
        {
            case "true" or "1" or "yes" or "si" or "sí" or "y":
                return true;
            case "false" or "0" or "no" or "n":
                return false;
            default:
                error(column, "INVALID_VALUE", $"'{text}' is not a boolean (true or false)");
                return null;
        }
    }

    private static T? Enum<T>(CsvRow row, HashSet<string> header, string column, Action<string, string, string> error, Func<string, T?> parse)
        where T : struct
    {
        if (Present(row, header, column) is not { } text)
        {
            return null;
        }

        var parsed = parse(text.ToUpperInvariant());
        if (parsed is null)
        {
            error(column, "INVALID_VALUE", $"'{text}' is not a valid value for {column}");
        }

        return parsed;
    }
}
