// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.History;

/// <summary>A line of a sale in the history (needs <c>customers.history.read</c>).</summary>
/// <param name="VariantId">The variant.</param>
/// <param name="Sku">The SKU.</param>
/// <param name="Name">The name.</param>
/// <param name="Quantity">The quantity.</param>
/// <param name="UnitPrice">The unit price.</param>
/// <param name="Total">The total of the line.</param>
public sealed record CustomerSaleLineDto(
    Guid VariantId,
    string Sku,
    string Name,
    [property: QuantityString] decimal Quantity,
    [property: MoneyString] decimal UnitPrice,
    [property: MoneyString] decimal Total);
