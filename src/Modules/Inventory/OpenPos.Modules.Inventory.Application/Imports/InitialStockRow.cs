// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Imports;

/// <summary>One row of the initial-stock CSV (<c>sku,quantity,unit_cost</c>). <paramref name="Row"/> is the 1-based data row for error reports.</summary>
/// <param name="Row">1-based data row number.</param>
/// <param name="Sku">SKU of the variant.</param>
/// <param name="Quantity">Initial quantity.</param>
/// <param name="UnitCost">Unit cost, or null to use the catalog cost.</param>
public sealed record InitialStockRow(int Row, [property: SensitiveDataExempt] string Sku, decimal Quantity, decimal? UnitCost);
