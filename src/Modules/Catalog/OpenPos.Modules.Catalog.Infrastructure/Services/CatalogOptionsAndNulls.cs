// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Errors;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OpenPos.Modules.Catalog.Domain;
using OpenPos.Modules.Inventory.Contracts;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Catalog.Infrastructure.Services;

/// <summary>One scale prefix as written in configuration (<c>Catalog:ScaleBarcodes:Prefixes</c>).</summary>
public sealed class ScalePrefixOptions
{
    public string Prefix { get; set; } = string.Empty;

    public ScaleValueKind Kind { get; set; } = ScaleValueKind.Price;

    public int Decimals { get; set; }
}

/// <summary>
/// Scale barcode configuration (CAT-01 RN-6). Layout <c>PP IIIII VVVVV C</c>; with no prefixes configured, 20 to 24 carry a price
/// (whole currency units) and 25 to 29 a weight (grams, 3 decimals).
/// </summary>
public sealed class ScaleBarcodeOptions
{
    public const string Section = "Catalog:ScaleBarcodes";

    public bool Enabled { get; set; } = true;

    public int ItemLength { get; set; } = 5;

    public int ValueLength { get; set; } = 5;

    public bool ValidateCheckDigit { get; set; } = true;

    public List<ScalePrefixOptions> Prefixes { get; set; } = [];

    public ScaleBarcodeLayout ToLayout() =>
        Prefixes.Count == 0 && ItemLength == 5 && ValueLength == 5
            ? ScaleBarcodeLayout.Default with { ValidateCheckDigit = ValidateCheckDigit }
            : new ScaleBarcodeLayout(
                Prefixes.Count == 0 ? ScaleBarcodeLayout.Default.Prefixes : [.. Prefixes.Select(p => new ScalePrefix(p.Prefix, p.Kind, p.Decimals))],
                Prefixes.Count == 0 ? 2 : Prefixes[0].Prefix.Length,
                ItemLength,
                ValueLength,
                ValidateCheckDigit);
}

/// <summary>Used until the Inventory module registers the real implementation: reports no stock information.</summary>
internal sealed class NullStockAvailabilityQuery : IStockAvailabilityQuery
{
    public Task<IReadOnlyDictionary<Guid, decimal>> GetAvailableAsync(Guid branchId, IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyDictionary<Guid, decimal>>(new Dictionary<Guid, decimal>());
}

/// <summary>Maps the unique-index races (two simultaneous creations) to the same errors the handlers return for the sequential case.</summary>
internal sealed class CatalogUniqueViolationMapper : IExceptionMapper
{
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
