// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Services;

/// <summary>One scale prefix as written in configuration (<c>Catalog:ScaleBarcodes:Prefixes</c>).</summary>
public sealed class ScalePrefixOptions
{
    /// <summary>Gets or sets the two-digit prefix that identifies a scale barcode.</summary>
    public string Prefix { get; set; } = string.Empty;

    /// <summary>Gets or sets whether the value field carries a price or a weight.</summary>
    public ScaleValueKind Kind { get; set; } = ScaleValueKind.Price;

    /// <summary>Gets or sets the number of decimals of the value field.</summary>
    public int Decimals { get; set; }
}

/// <summary>
/// Scale barcode configuration (CAT-01 RN-6). Layout <c>PP IIIII VVVVV C</c>; with no prefixes configured, 20 to 24 carry a price
/// (whole currency units) and 25 to 29 a weight (grams, 3 decimals).
/// </summary>
public sealed class ScaleBarcodeOptions
{
    /// <summary>The configuration section the options are bound to.</summary>
    public const string Section = "Catalog:ScaleBarcodes";

    /// <summary>Gets or sets whether scale barcodes are recognized.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Gets or sets the number of digits of the item code.</summary>
    public int ItemLength { get; set; } = 5;

    /// <summary>Gets or sets the number of digits of the price or weight.</summary>
    public int ValueLength { get; set; } = 5;

    /// <summary>Gets or sets whether the EAN check digit is verified.</summary>
    public bool ValidateCheckDigit { get; set; } = true;

    /// <summary>Gets or sets the configured prefixes; empty means the default layout.</summary>
    public List<ScalePrefixOptions> Prefixes { get; set; } = [];

    /// <summary>Builds the barcode layout described by these options.</summary>
    /// <returns>The layout used by the scale barcode parser.</returns>
    public ScaleBarcodeLayout ToLayout() =>
        Prefixes.Count == 0 && ItemLength == 5 && ValueLength == 5
            ? ScaleBarcodeLayout.Default with { ValidateCheckDigit = ValidateCheckDigit }
            : new ScaleBarcodeLayout(
                Prefixes.Count == 0 ? ScaleBarcodeLayout.Default.Prefixes : [.. Prefixes.Select(prefix => new ScalePrefix(prefix.Prefix, prefix.Kind, prefix.Decimals))],
                Prefixes.Count == 0 ? 2 : Prefixes[0].Prefix.Length,
                ItemLength,
                ValueLength,
                ValidateCheckDigit);
}

/// <summary>Used until the Inventory module registers the real implementation: reports no stock information.</summary>
internal sealed class NullStockAvailabilityQuery : IStockAvailabilityQuery
{
    /// <inheritdoc />
    public Task<IReadOnlyDictionary<Guid, decimal>> GetAvailableAsync(Guid branchId, IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<Guid, decimal>>(new Dictionary<Guid, decimal>());
}

/// <summary>Maps the unique-index races (two simultaneous creations) to the same errors the handlers return for the sequential case.</summary>
internal sealed class CatalogUniqueViolationMapper : IExceptionMapper
{
    /// <inheritdoc />
    public Error? Map(Exception exception)
    {
        if (exception is not DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg })
        {
            return null;
        }

        return pg.ConstraintName switch
        {
            "ix_product_variants_sku_lower" => Error.From(ErrorCodes.SkuTaken, detail: "The SKU is already in use"),
            "ix_variant_barcodes_code" => Error.From(ErrorCodes.BarcodeTaken, detail: "The barcode already belongs to another product"),
            "ix_tax_profiles_is_default" => Error.From(ErrorCodes.DefaultProfileRequired, detail: "Another profile became the default at the same time"),
            "pk_products" or "pk_product_variants" or "pk_categories" => Error.Validation("id", "is already in use", "id_taken"),
            _ => null,
        };
    }
}
