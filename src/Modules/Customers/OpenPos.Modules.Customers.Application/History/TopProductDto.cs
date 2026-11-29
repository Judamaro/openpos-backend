// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.History;

/// <summary>A product of the top-5 list.</summary>
/// <param name="VariantId">The variant.</param>
/// <param name="Sku">The SKU.</param>
/// <param name="Name">The name.</param>
/// <param name="Units">The units bought.</param>
public sealed record TopProductDto(Guid VariantId, string Sku, string Name, [property: QuantityString] decimal Units);
