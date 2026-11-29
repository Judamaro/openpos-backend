// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Products;

/// <summary>A barcode sent by a client.</summary>
/// <param name="Code">The barcode.</param>
/// <param name="Symbology">The wire name of the symbology, or null to detect it.</param>
public sealed record BarcodeInput([property: SensitiveDataExempt] string Code, string? Symbology);
