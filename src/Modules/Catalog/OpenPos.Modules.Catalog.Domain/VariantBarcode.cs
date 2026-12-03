// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>A barcode that identifies a variant.</summary>
public sealed class VariantBarcode : VersionedEntity<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private VariantBarcode()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="VariantBarcode" /> class.</summary>
    /// <param name="variantId">The variant the barcode identifies.</param>
    /// <param name="code">The barcode value.</param>
    /// <param name="symbology">The symbology of the barcode.</param>
    public VariantBarcode(Guid variantId, string code, BarcodeSymbology symbology)
    {
        Id = Guid.CreateVersion7();
        VariantId = variantId;
        Code = code;
        Symbology = symbology;
    }

    /// <summary>Gets the variant the barcode identifies.</summary>
    public Guid VariantId { get; private set; }

    /// <summary>Gets the barcode value.</summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>Gets the symbology of the barcode.</summary>
    public BarcodeSymbology Symbology { get; private set; }
}
