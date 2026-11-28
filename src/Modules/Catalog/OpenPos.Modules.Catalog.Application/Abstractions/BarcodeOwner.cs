// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Abstractions;

/// <summary>The variant that owns a barcode.</summary>
/// <param name="Code">The barcode.</param>
/// <param name="VariantId">The owning variant.</param>
/// <param name="Sku">The SKU of the owning variant.</param>
public sealed record BarcodeOwner(string Code, Guid VariantId, string Sku);
