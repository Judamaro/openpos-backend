// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.Abstractions;

/// <summary>A product in the top list of a customer.</summary>
/// <param name="VariantId">The variant.</param>
/// <param name="Sku">The SKU.</param>
/// <param name="Name">The name.</param>
/// <param name="Units">The units bought.</param>
public sealed record TopProductView(Guid VariantId, string Sku, string Name, decimal Units);
