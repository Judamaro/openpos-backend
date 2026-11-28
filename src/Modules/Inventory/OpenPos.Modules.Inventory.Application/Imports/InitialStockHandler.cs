// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Imports;

/// <summary>Handler of <see cref="ImportInitialStockCommand"/>.</summary>
/// <param name="catalog">Reads variant data from the Catalog module.</param>
/// <param name="store">Persistence port of the ledger.</param>
/// <param name="engine">Applies the movements to the ledger.</param>
/// <param name="actor">The current caller.</param>
/// <param name="audit">Audit log.</param>
internal sealed class InitialStockHandler(
    ICatalogReader catalog,
    IStockLedgerStore store,
    StockLedgerEngine engine,
    ICurrentActor actor,
    IAuditLog audit) : ICommandHandler<ImportInitialStockCommand, InitialStockImportResult>
{
    /// <inheritdoc />
    public async Task<Result<InitialStockImportResult>> Handle(ImportInitialStockCommand command, CancellationToken cancellationToken)
    {
        var branch = BranchResolver.Resolve(command.BranchId, actor);
        if (branch.IsFailure)
        {
            return branch.Error;
        }

        if (command.Rows.Count == 0)
        {
            return StockImportErrors.NoRows();
        }

        if (command.Rows.Count > InitialStockLimits.MaxRows)
        {
            return StockImportErrors.TooManyRows(InitialStockLimits.MaxRows);
        }

        var variants = await catalog.FindBySkusAsync([.. command.Rows.Select(row => row.Sku)], cancellationToken);
        var errors = new List<FieldError>();
        var seen = new HashSet<Guid>();
        var resolved = new List<(InitialStockRow Row, SellableVariant Variant)>();

        foreach (var row in command.Rows)
        {
            var field = $"rows[{row.Row}]";
            if (!variants.TryGetValue(row.Sku.Trim().ToLowerInvariant(), out var variant) || variant.IsDeleted)
            {
                errors.Add(new FieldError($"{field}.sku", "SKU_NOT_FOUND", $"unknown SKU '{row.Sku}'"));
                continue;
            }

            if (!variant.TrackStock)
            {
                errors.Add(new FieldError($"{field}.sku", ErrorCodes.NotTracked, $"{variant.Sku} does not track stock"));
            }
            else if (row.Quantity <= 0 || decimal.Round(row.Quantity, 3) != row.Quantity)
            {
                errors.Add(new FieldError($"{field}.quantity", ErrorCodes.InvalidQuantity, "must be greater than zero with at most 3 decimals"));
            }
            else if (row.UnitCost is < 0)
            {
                errors.Add(new FieldError($"{field}.unit_cost", "invalid", "must not be negative"));
            }
            else if (!seen.Add(variant.VariantId))
            {
                errors.Add(new FieldError($"{field}.sku", "DUPLICATE_SKU", $"{variant.Sku} appears more than once"));
            }
            else
            {
                resolved.Add((row, variant));
            }
        }

        if (errors.Count == 0)
        {
            // Lock first so a concurrent first movement cannot slip in between the check and the write.
            var ids = resolved.Select(entry => entry.Variant.VariantId).ToArray();
            await store.LockLevelsAsync(branch.Value, ids, cancellationToken);
            var used = await store.VariantsWithMovementsAsync(branch.Value, ids, cancellationToken);
            errors.AddRange(resolved
                .Where(entry => used.Contains(entry.Variant.VariantId))
                .Select(entry => new FieldError($"rows[{entry.Row.Row}].sku", ErrorCodes.InitialStockNotAllowed, $"{entry.Variant.Sku} already has stock movements in this branch")));
        }

        if (errors.Count > 0)
        {
            store.DiscardChanges();
            var code = errors.Any(error => error.Code == ErrorCodes.InitialStockNotAllowed)
                ? ErrorCodes.InitialStockNotAllowed
                : errors.Select(error => error.Code).Distinct().Count() == 1 && ErrorCodes.IsKnown(errors[0].Code) ? errors[0].Code : ErrorCodes.ValidationFailed;
            return StockImportErrors.Rejected(code, errors);
        }

        var importId = Guid.CreateVersion7();
        var intents = resolved
            .Select(entry => new MovementIntent(entry.Variant.VariantId, MovementType.Initial, entry.Row.Quantity, entry.Row.UnitCost ?? entry.Variant.Cost, "INITIAL_IMPORT", importId, null, null))
            .ToList();

        var prepared = await engine.PrepareAsync(new PostingRequest(branch.Value, OfflineOrigin: false, intents), cancellationToken);
        if (prepared.IsFailure)
        {
            return prepared.Error;
        }

        await engine.CommitAsync(prepared.Value, cancellationToken);
        await audit.RecordAsync(
            new AuditEntry(
                "inventory.initial_stock.imported",
                "stock_import",
                importId.ToString(),
                After: new { rows = command.Rows.Count, total_value = decimal.Round(prepared.Value.TotalValue, 4) },
                BranchId: branch.Value),
            cancellationToken);
        return new InitialStockImportResult(importId, command.Rows.Count, resolved.Count);
    }
}
