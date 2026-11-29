// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Contracts;

/// <summary>One line of a sale in a customer's history (only returned when the caller asked for the detail).</summary>
/// <param name="VariantId">The variant.</param>
/// <param name="Sku">The SKU at the time of the sale.</param>
/// <param name="Name">The name at the time of the sale.</param>
/// <param name="Quantity">The quantity.</param>
/// <param name="UnitPrice">The unit price.</param>
/// <param name="Total">The total of the line.</param>
public sealed record CustomerSaleLine(Guid VariantId, string Sku, string Name, decimal Quantity, decimal UnitPrice, decimal Total);
