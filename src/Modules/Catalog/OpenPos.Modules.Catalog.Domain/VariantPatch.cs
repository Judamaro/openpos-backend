// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>Partial update of a variant (prices are changed through <see cref="ProductVariant.ChangePrice" />).</summary>
/// <param name="Sku">The new SKU, or null to keep it.</param>
/// <param name="NameSuffix">The new name suffix.</param>
/// <param name="LowStockThreshold">The new low-stock threshold.</param>
public sealed record VariantPatch([property: SensitiveDataExempt] string? Sku = null, Patchable<string?> NameSuffix = default, Patchable<decimal?> LowStockThreshold = default);
