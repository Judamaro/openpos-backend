// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.ValueObjects;

namespace OpenPos.Modules.Catalog.Contracts;

/// <summary>
/// Snapshot of a sellable variant (spec CAT-01 / POS-04 inputs). Prices follow <c>prices_include_tax</c> of the business settings;
/// the cost is always net. Immutable and detached: callers must not cache it across requests.
/// </summary>
public sealed record SellableVariant(
    Guid VariantId,
    Guid ProductId,
    Guid? CategoryId,
    string Sku,
    string DisplayName,
    decimal Price,
    decimal Cost,
    bool TrackStock,
    SellBy SellBy,
    string Uom,
    bool AllowNegativeStock,
    bool AllowZeroPrice,
    bool NoDiscount,
    bool IsActive,
    bool IsDeleted,
    decimal? LowStockThreshold,
    Guid? TaxProfileId);

/// <summary>How a code was resolved by <see cref="ICatalogReader.FindByCodeAsync"/>.</summary>
public enum CodeMatch
{
    Barcode,
    Sku,
    Scale,
}

/// <summary>A variant found by code, with the quantity or price embedded in a scale barcode (CAT-01 RN-6).</summary>
public sealed record CodeLookupResult(SellableVariant Variant, CodeMatch MatchedBy, decimal? EmbeddedQuantity, decimal? EmbeddedPrice);

/// <summary>
/// Public API of the Catalog module for Inventory, Sales and Reporting. Implemented over the caller's transaction
/// (<c>IDbSession</c>), so it can be used inside another module's unit of work.
/// </summary>
public interface ICatalogReader
{
    /// <summary>The variant, including archived and soft-deleted ones (flags tell), or null when the id never existed.</summary>
    Task<SellableVariant?> GetVariantAsync(Guid variantId, CancellationToken cancellationToken = default);

    /// <summary>Batch version of <see cref="GetVariantAsync"/>; unknown ids are simply absent from the result.</summary>
    Task<IReadOnlyDictionary<Guid, SellableVariant>> GetVariantsAsync(IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken = default);

    /// <summary>Variants by SKU (case-insensitive; the keys are lower-cased SKUs). Archived variants are included, soft-deleted ones are flagged; unknown SKUs are absent.</summary>
    Task<IReadOnlyDictionary<string, SellableVariant>> FindBySkusAsync(IReadOnlyCollection<string> skus, CancellationToken cancellationToken = default);

    /// <summary>Ids of the non-deleted variants whose SKU or display name contains <paramref name="text"/> (accent- and case-insensitive), at most <paramref name="limit"/>.</summary>
    Task<IReadOnlyList<Guid>> SearchVariantIdsAsync(string text, int limit, CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves a scanned or typed code: barcode, then SKU (case-insensitive), then scale barcode. Only active variants of active products.
    /// Null when nothing matches. An ambiguous code is reported through <see cref="CodeLookupOutcome.CodeAmbiguous"/>.
    /// </summary>
    Task<CodeLookupOutcome> FindByCodeAsync(string code, CancellationToken cancellationToken = default);
}

/// <summary>Outcome of a code lookup: a match, nothing, or an ambiguity (a barcode of one variant equals the SKU of another).</summary>
public sealed record CodeLookupOutcome(CodeLookupResult? Match, bool CodeAmbiguous)
{
    public static CodeLookupOutcome NotFound { get; } = new(null, false);

    public static CodeLookupOutcome Ambiguous { get; } = new(null, true);

    public static CodeLookupOutcome Found(CodeLookupResult match) => new(match, false);
}

/// <summary>One rate of a resolved profile. <c>Rate</c> is a fraction in percent units (19 = 19 %) for <c>Percent</c>, an amount per unit for <c>FixedPerUnit</c>.</summary>
public sealed record ResolvedTaxRate(Guid RateId, string Name, TaxRateType Type, decimal Rate, bool IsCompound, string? FiscalCode, int Sequence);

/// <summary>The tax profile that applies to a variant at an instant, with its rates in application order (compound rates build on the previous ones).</summary>
public sealed record ResolvedTaxProfile(Guid ProfileId, string ProfileName, TaxSource Source, IReadOnlyList<ResolvedTaxRate> Rates);

/// <summary>Public API: effective tax of a variant (spec CFG-05 RN-3 and RN-4).</summary>
public interface ITaxResolver
{
    /// <summary>
    /// Resolves product, then category, then ancestor categories, then the business default profile, and keeps the rates valid on the
    /// business-local date of <paramref name="instantUtc"/> (time zone of the business settings). Null when the variant does not exist or
    /// no profile applies (no default profile configured).
    /// </summary>
    Task<ResolvedTaxProfile?> ResolveAsync(Guid variantId, DateTimeOffset instantUtc, CancellationToken cancellationToken = default);
}
