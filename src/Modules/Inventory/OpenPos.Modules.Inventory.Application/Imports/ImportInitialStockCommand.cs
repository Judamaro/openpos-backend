// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Imports;

/// <summary>
/// POST /imports/initial-stock. All or nothing: every row is checked first (unknown SKU, NOT_TRACKED, quantity, cost, duplicates and
/// INITIAL_STOCK_NOT_ALLOWED when the variant already has movements in the branch) and any failure writes nothing.
/// </summary>
/// <param name="BranchId">Branch to load; defaults to the branch of the token.</param>
/// <param name="Rows">Rows of the file.</param>
[Audited(PermissionCodes.InventoryAdjust)]
public sealed record ImportInitialStockCommand(Guid? BranchId, IReadOnlyList<InitialStockRow> Rows) : ICommand<InitialStockImportResult>;
