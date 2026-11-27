// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Application.Abstractions.Security;
using OpenPos.Modules.Catalog.Contracts;
using OpenPos.Modules.Inventory.Application.Abstractions;
using OpenPos.Modules.Inventory.Application.Ledger;
using OpenPos.Modules.Inventory.Domain;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.Security;

namespace OpenPos.Modules.Inventory.Application.Imports;

/// <summary>One row of the initial-stock CSV (<c>sku,quantity,unit_cost</c>). <paramref name="Row"/> is the 1-based data row for error reports.</summary>
public sealed record InitialStockRow(int Row, [property: SensitiveDataExempt] string Sku, decimal Quantity, decimal? UnitCost);

/// <summary>Limits of the synchronous initial-stock import.</summary>
public static class InitialStockLimits
{
    public const int MaxRows = 10_000;
    public const int MaxBytes = 5 * 1024 * 1024;
}

public sealed record InitialStockImportResult(Guid ImportId, int Rows, int Applied);

/// <summary>
/// POST /imports/initial-stock. All or nothing: every row is checked first (unknown SKU, NOT_TRACKED, quantity, cost, duplicates and
/// INITIAL_STOCK_NOT_ALLOWED when the variant already has movements in the branch) and any failure writes nothing.
/// </summary>
[Audited(PermissionCodes.InventoryAdjust)]
public sealed record ImportInitialStockCommand(Guid? BranchId, IReadOnlyList<InitialStockRow> Rows) : ICommand<InitialStockImportResult>;

internal sealed class InitialStockHandler(
    ICatalogReader catalog,
    IStockLedgerStore store,
    StockLedgerEngine engine,
    ICurrentActor actor,
    IAuditLog audit) : ICommandHandler<ImportInitialStockCommand, InitialStockImportResult>
{
    public async Task<Result<InitialStockImportResult>> Handle(ImportInitialStockCommand command, CancellationToken cancellationToken)
    {
        var branch = BranchResolver.Resolve(command.BranchId, actor);
        if (branch.IsFailure)
        {
            return branch.Error;
        }

        if (command.Rows.Count == 0)
        {
            return Error.Validation("rows", "the file has no data rows", "required");
        }

        if (command.Rows.Count > InitialStockLimits.MaxRows)
        {
            return Error.From(ErrorCodes.LineLimitExceeded, detail: $"at most {InitialStockLimits.MaxRows} rows are accepted");
        }

        var variants = await catalog.FindBySkusAsync([.. command.Rows.Select(r => r.Sku)], cancellationToken);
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
            var ids = resolved.Select(r => r.Variant.VariantId).ToArray();
            await store.LockLevelsAsync(branch.Value, ids, cancellationToken);
            var used = await store.VariantsWithMovementsAsync(branch.Value, ids, cancellationToken);
            errors.AddRange(resolved
                .Where(r => used.Contains(r.Variant.VariantId))
                .Select(r => new FieldError($"rows[{r.Row.Row}].sku", ErrorCodes.InitialStockNotAllowed, $"{r.Variant.Sku} already has stock movements in this branch")));
        }

        if (errors.Count > 0)
        {
            store.DiscardChanges();
            var code = errors.Any(e => e.Code == ErrorCodes.InitialStockNotAllowed)
                ? ErrorCodes.InitialStockNotAllowed
                : errors.Select(e => e.Code).Distinct().Count() == 1 && ErrorCodes.IsKnown(errors[0].Code) ? errors[0].Code : ErrorCodes.ValidationFailed;
            return Error.From(code, detail: $"{errors.Count} row(s) were rejected; nothing was imported", errors: errors);
        }

        var importId = Guid.CreateVersion7();
        var intents = resolved
            .Select(r => new MovementIntent(r.Variant.VariantId, MovementType.Initial, r.Row.Quantity, r.Row.UnitCost ?? r.Variant.Cost, "INITIAL_IMPORT", importId, null, null))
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
