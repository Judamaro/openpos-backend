// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Persistence.Configurations;

/// <summary>Maps variant barcodes to the <c>catalog</c> schema.</summary>
internal sealed class VariantBarcodeConfiguration : IEntityTypeConfiguration<VariantBarcode>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<VariantBarcode> builder)
    {
        builder.ToTable("variant_barcodes");
        builder.HasKey(barcode => barcode.Id);
        builder.Property(barcode => barcode.Id).ValueGeneratedNever(); // client-generated ids: a barcode added to a tracked variant must be inserted, not updated
        builder.Property(barcode => barcode.Code).IsRequired().HasMaxLength(80);
        builder.Property(barcode => barcode.Symbology).HasConversion(symbology => BarcodeSymbologies.ToWire(symbology), wire => ParseSymbology(wire)).HasMaxLength(10);
        builder.HasIndex(barcode => barcode.Code).IsUnique();
        builder.HasIndex(barcode => barcode.VariantId);
    }

    private static BarcodeSymbology ParseSymbology(string wire) =>
        BarcodeSymbologies.TryParse(wire, out var parsed) ? parsed : BarcodeSymbology.Internal;
}
