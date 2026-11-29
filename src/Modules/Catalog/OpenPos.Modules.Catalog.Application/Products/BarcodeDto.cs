// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Products;

/// <summary>A barcode of a variant.</summary>
/// <param name="Code">The barcode.</param>
/// <param name="Symbology">The wire name of the symbology.</param>
public sealed record BarcodeDto(string Code, string Symbology);
