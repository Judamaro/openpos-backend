// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Events;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.Security;
using OpenPos.SharedKernel.ValueObjects;

namespace OpenPos.Modules.Catalog.Domain;

public sealed record ProductArchivedDomainEvent(Guid ProductId) : DomainEvent;

public sealed record ProductRestoredDomainEvent(Guid ProductId) : DomainEvent;

public sealed record VariantPriceChangedDomainEvent(Guid VariantId, Guid ProductId, decimal OldPrice, decimal NewPrice, decimal OldCost, decimal NewCost, string? Reason) : DomainEvent;

public sealed record ProductDraft(
    Guid? Id,
    Guid? CategoryId,
    string Name,
    string? Description,
    string? Brand,
    Guid? TaxProfileId,
    bool TrackStock,
    SellBy SellBy,
    string? Uom,
    bool AllowZeroPrice,
    bool AllowNegativeStock,
    bool NoDiscount,
    Guid? ImageAssetId);

public sealed record ProductPatch(
    string? Name = null,
    Patchable<string?> Description = default,
    Patchable<string?> Brand = default,
    Patchable<Guid?> CategoryId = default,
    Patchable<Guid?> TaxProfileId = default,
    bool? TrackStock = null,
    SellBy? SellBy = null,
    string? Uom = null,
    bool? AllowZeroPrice = null,
    bool? AllowNegativeStock = null,
    bool? NoDiscount = null,
    Patchable<Guid?> ImageAssetId = default);

/// <summary>The thing being described (name, brand, category, tax, stock policy). What is scanned and priced is its <see cref="ProductVariant"/>.</summary>
public sealed class Product : AggregateRoot<Guid>
{
    public static readonly IReadOnlyList<string> WeightUnits = ["kg", "g", "lb", "L"];

    private Product()
    {
    }

    public Guid? CategoryId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string? Description { get; private set; }

    public string? Brand { get; private set; }

    public Guid? TaxProfileId { get; private set; }

    public bool TrackStock { get; private set; } = true;

    public SellBy SellBy { get; private set; }

    public string Uom { get; private set; } = "unit";

    public bool AllowZeroPrice { get; private set; }

    public bool AllowNegativeStock { get; private set; }

    public bool NoDiscount { get; private set; }

    public Guid? ImageAssetId { get; private set; }

    public ItemStatus Status { get; private set; } = ItemStatus.Active;

    public DateTimeOffset? DeletedAt { get; private set; }

    public static Result<Product> Create(ProductDraft draft)
    {
        var product = new Product { Id = draft.Id ?? Guid.CreateVersion7() };
        var applied = product.Apply(new ProductPatch(
            draft.Name,
            Patchable<string?>.Of(draft.Description),
            Patchable<string?>.Of(draft.Brand),
            Patchable<Guid?>.Of(draft.CategoryId),
            Patchable<Guid?>.Of(draft.TaxProfileId),
            draft.TrackStock,
            draft.SellBy,
            draft.Uom ?? (draft.SellBy == SellBy.Weight ? "kg" : "unit"),
            draft.AllowZeroPrice,
            draft.AllowNegativeStock,
            draft.NoDiscount,
            Patchable<Guid?>.Of(draft.ImageAssetId)));
        return applied.IsFailure ? applied.Error : product;
    }

    /// <summary>Applies the patch and returns the names of the fields that changed.</summary>
    public Result<IReadOnlyList<string>> Update(ProductPatch patch) => Apply(patch);

    public Result Archive()
    {
        if (Status == ItemStatus.Active)
        {
            Status = ItemStatus.Archived;
            Raise(new ProductArchivedDomainEvent(Id));
        }

        return Result.Success();
    }

    public Result Restore()
    {
        if (Status == ItemStatus.Archived)
        {
            Status = ItemStatus.Active;
            Raise(new ProductRestoredDomainEvent(Id));
        }

        return Result.Success();
    }

    public void SoftDelete(DateTimeOffset now) => DeletedAt = now;

    private Result<IReadOnlyList<string>> Apply(ProductPatch patch)
    {
        var name = patch.Name is null ? Name : patch.Name.Trim();
        if (name.Length is 0 or > 200)
        {
            return Error.Validation("name", "must be 1 to 200 characters");
        }

        var sellBy = patch.SellBy ?? SellBy;
        var uom = NormalizeUom(patch.Uom ?? Uom);
        if (sellBy == SellBy.Weight && !WeightUnits.Contains(uom))
        {
            return Error.Validation("uom", "products sold by weight use kg, g, lb or L", "invalid_uom");
        }

        if (uom.Length is 0 or > 10)
        {
            return Error.Validation("uom", "must be 1 to 10 characters", "invalid_uom");
        }

        var description = patch.Description.IsSet ? Clean(patch.Description.Value, 2000) : Description;
        var brand = patch.Brand.IsSet ? Clean(patch.Brand.Value, 100) : Brand;
        if ((patch.Description.IsSet && patch.Description.Value is { Length: > 2000 }) || (patch.Brand.IsSet && patch.Brand.Value is { Length: > 100 }))
        {
            return Error.Validation(patch.Brand.IsSet && patch.Brand.Value is { Length: > 100 } ? "brand" : "description", "is too long");
        }

        var changed = new List<string>();
        Set(changed, "name", Name, name, v => Name = v);
        Set(changed, "description", Description, description, v => Description = v);
        Set(changed, "brand", Brand, brand, v => Brand = v);
        Set(changed, "category_id", CategoryId, patch.CategoryId.IsSet ? patch.CategoryId.Value : CategoryId, v => CategoryId = v);
        Set(changed, "tax_profile_id", TaxProfileId, patch.TaxProfileId.IsSet ? patch.TaxProfileId.Value : TaxProfileId, v => TaxProfileId = v);
        Set(changed, "track_stock", TrackStock, patch.TrackStock ?? TrackStock, v => TrackStock = v);
        Set(changed, "sell_by", SellBy, sellBy, v => SellBy = v);
        Set(changed, "uom", Uom, uom, v => Uom = v);
        Set(changed, "allow_zero_price", AllowZeroPrice, patch.AllowZeroPrice ?? AllowZeroPrice, v => AllowZeroPrice = v);
        Set(changed, "allow_negative_stock", AllowNegativeStock, patch.AllowNegativeStock ?? AllowNegativeStock, v => AllowNegativeStock = v);
        Set(changed, "no_discount", NoDiscount, patch.NoDiscount ?? NoDiscount, v => NoDiscount = v);
        Set(changed, "image_asset_id", ImageAssetId, patch.ImageAssetId.IsSet ? patch.ImageAssetId.Value : ImageAssetId, v => ImageAssetId = v);
        return changed;
    }

    private static string NormalizeUom(string uom)
    {
        var trimmed = uom.Trim();
        return trimmed.Equals("l", StringComparison.OrdinalIgnoreCase) && trimmed.Length == 1 ? "L" : trimmed.ToLowerInvariant() is var lower && WeightUnits.Contains(lower) ? lower : trimmed;
    }

    private static string? Clean(string? value, int max) => string.IsNullOrWhiteSpace(value) ? null : value.Trim() is { } t && t.Length > max ? t : value.Trim();

    private static void Set<T>(List<string> changed, string field, T current, T next, Action<T> assign)
    {
        if (!EqualityComparer<T>.Default.Equals(current, next))
        {
            assign(next);
            changed.Add(field);
        }
    }
}

public sealed class VariantBarcode : Entity<Guid>
{
    private VariantBarcode()
    {
    }

    public VariantBarcode(Guid variantId, string code, BarcodeSymbology symbology)
    {
        Id = Guid.CreateVersion7();
        VariantId = variantId;
        Code = code;
        Symbology = symbology;
    }

    public Guid VariantId { get; private set; }

    public string Code { get; private set; } = string.Empty;

    public BarcodeSymbology Symbology { get; private set; }
}

/// <summary>One row of <c>price_history</c>: append-only record of a price or cost change (CAT-01 RN-8).</summary>
public sealed class PriceHistoryEntry
{
    private PriceHistoryEntry()
    {
    }

    public PriceHistoryEntry(Guid variantId, decimal oldPrice, decimal newPrice, decimal oldCost, decimal newCost, Guid? changedBy, DateTimeOffset changedAt, string? reason)
    {
        Id = Guid.CreateVersion7();
        VariantId = variantId;
        OldPrice = oldPrice;
        NewPrice = newPrice;
        OldCost = oldCost;
        NewCost = newCost;
        ChangedBy = changedBy;
        ChangedAt = changedAt;
        Reason = reason;
    }

    public Guid Id { get; private set; }

    public Guid VariantId { get; private set; }

    public decimal OldPrice { get; private set; }

    public decimal NewPrice { get; private set; }

    public decimal OldCost { get; private set; }

    public decimal NewCost { get; private set; }

    public Guid? ChangedBy { get; private set; }

    public DateTimeOffset ChangedAt { get; private set; }

    public string? Reason { get; private set; }
}

public sealed record VariantPatch([property: SensitiveDataExempt] string? Sku = null, Patchable<string?> NameSuffix = default, Patchable<decimal?> LowStockThreshold = default);

/// <summary>What is scanned, priced and stocked. The MVP has exactly one (default) variant per product.</summary>
public sealed class ProductVariant : AggregateRoot<Guid>
{
    public const decimal MaxMoney = 999_999_999_999_999m;

    private readonly List<VariantBarcode> _barcodes = [];

    private ProductVariant()
    {
    }

    public Guid ProductId { get; private set; }

    public string Sku { get; private set; } = string.Empty;

    public string? NameSuffix { get; private set; }

    public decimal Price { get; private set; }

    public decimal Cost { get; private set; }

    public bool IsDefault { get; private set; }

    public decimal? LowStockThreshold { get; private set; }

    public ItemStatus Status { get; private set; } = ItemStatus.Active;

    public DateTimeOffset? DeletedAt { get; private set; }

    public IReadOnlyList<VariantBarcode> Barcodes => _barcodes;

    public static Result<ProductVariant> CreateDefault(Guid productId, string sku, decimal price, decimal cost, bool allowZeroPrice, decimal? lowStockThreshold, string? nameSuffix = null, Guid? id = null)
    {
        var validated = ValidateMoney(price, cost, allowZeroPrice);
        if (validated.IsFailure)
        {
            return validated.Error;
        }

        var skuResult = Domain.ProductVariant.CheckSku(sku);
        if (skuResult.IsFailure)
        {
            return skuResult.Error;
        }

        var variant = new ProductVariant
        {
            Id = id ?? Guid.CreateVersion7(),
            ProductId = productId,
            Sku = skuResult.Value,
            NameSuffix = string.IsNullOrWhiteSpace(nameSuffix) ? null : nameSuffix.Trim(),
            Price = price,
            Cost = cost,
            IsDefault = true,
        };
        var threshold = variant.ApplyThreshold(Patchable<decimal?>.Of(lowStockThreshold));
        return threshold.IsFailure ? threshold.Error : variant;
    }

    public static Result<string> CheckSku(string? sku)
    {
        var created = OpenPos.SharedKernel.ValueObjects.Sku.Create(sku);
        return created.IsFailure ? created.Error : created.Value.Value;
    }

    /// <summary>Updates SKU, name suffix and low-stock threshold; prices go through <see cref="ChangePrice"/>.</summary>
    public Result<IReadOnlyList<string>> Update(VariantPatch patch)
    {
        var changed = new List<string>();
        if (patch.Sku is not null)
        {
            var sku = CheckSku(patch.Sku);
            if (sku.IsFailure)
            {
                return sku.Error;
            }

            if (sku.Value != Sku)
            {
                Sku = sku.Value;
                changed.Add("sku");
            }
        }

        if (patch.NameSuffix.IsSet)
        {
            var suffix = string.IsNullOrWhiteSpace(patch.NameSuffix.Value) ? null : patch.NameSuffix.Value.Trim();
            if (suffix != NameSuffix)
            {
                NameSuffix = suffix;
                changed.Add("name_suffix");
            }
        }

        if (patch.LowStockThreshold.IsSet)
        {
            var before = LowStockThreshold;
            var applied = ApplyThreshold(patch.LowStockThreshold);
            if (applied.IsFailure)
            {
                return applied.Error;
            }

            if (before != LowStockThreshold)
            {
                changed.Add("low_stock_threshold");
            }
        }

        return changed;
    }

    /// <summary>
    /// Changes price and/or cost. Returns the history row to persist, or null when nothing changed. Raises
    /// <see cref="VariantPriceChangedDomainEvent"/>. A zero price needs <paramref name="allowZeroPrice"/> (ZERO_PRICE_NOT_ALLOWED).
    /// </summary>
    public Result<PriceHistoryEntry?> ChangePrice(decimal newPrice, decimal? newCost, bool allowZeroPrice, string? reason, Guid? changedBy, DateTimeOffset now)
    {
        var cost = newCost ?? Cost;
        var validated = ValidateMoney(newPrice, cost, allowZeroPrice);
        if (validated.IsFailure)
        {
            return validated.Error;
        }

        if (newPrice == Price && cost == Cost)
        {
            return Result<PriceHistoryEntry?>.Success(null);
        }

        var entry = new PriceHistoryEntry(Id, Price, newPrice, Cost, cost, changedBy, now, string.IsNullOrWhiteSpace(reason) ? null : reason.Trim());
        Raise(new VariantPriceChangedDomainEvent(Id, ProductId, Price, newPrice, Cost, cost, entry.Reason));
        Price = newPrice;
        Cost = cost;
        return entry;
    }

    /// <summary>Replaces the barcode set (diff: unchanged codes keep their rows). Duplicates inside the list are rejected.</summary>
    public Result SetBarcodes(IReadOnlyList<Barcode> barcodes)
    {
        if (barcodes.Select(b => b.Value).Distinct(StringComparer.Ordinal).Count() != barcodes.Count)
        {
            return Error.Validation("barcodes", "the same code is listed twice", "duplicate_barcode");
        }

        _barcodes.RemoveAll(existing => barcodes.All(b => b.Value != existing.Code));
        foreach (var barcode in barcodes.Where(b => _barcodes.All(existing => existing.Code != b.Value)))
        {
            _barcodes.Add(new VariantBarcode(Id, barcode.Value, barcode.Symbology));
        }

        return Result.Success();
    }

    public Result AddBarcode(Barcode barcode) =>
        _barcodes.Any(b => b.Code == barcode.Value) ? Result.Success() : SetBarcodes([.. _barcodes.Select(b => new Barcode(b.Code, b.Symbology)), barcode]);

    public void Archive() => Status = ItemStatus.Archived;

    public void Restore() => Status = ItemStatus.Active;

    public void SoftDelete(DateTimeOffset now)
    {
        DeletedAt = now;
        _barcodes.Clear();
    }

    public static Result ValidateMoney(decimal price, decimal cost, bool allowZeroPrice)
    {
        if (price < 0 || price > MaxMoney || decimal.Round(price, 4) != price)
        {
            return Error.Validation("price", "must be between 0 and 999999999999999 with at most 4 decimals");
        }

        if (cost < 0 || cost > MaxMoney || decimal.Round(cost, 4) != cost)
        {
            return Error.Validation("cost", "must be between 0 and 999999999999999 with at most 4 decimals");
        }

        return price == 0 && !allowZeroPrice
            ? Error.From(ErrorCodes.ZeroPriceNotAllowed, detail: "The product does not allow a zero price (allow_zero_price)")
            : Result.Success();
    }

    private Result ApplyThreshold(Patchable<decimal?> threshold)
    {
        if (threshold.Value is { } value && (value < 0 || value > 999_999_999_999m || decimal.Round(value, 3) != value))
        {
            return Error.Validation("low_stock_threshold", "must be a non-negative quantity with at most 3 decimals");
        }

        LowStockThreshold = threshold.Value;
        return Result.Success();
    }
}

/// <summary>Maps the wire names of barcode symbologies (EAN13, EAN8, UPCA, CODE128, INTERNAL).</summary>
public static class BarcodeSymbologies
{
    public static string ToWire(BarcodeSymbology symbology) => symbology switch
    {
        BarcodeSymbology.Ean13 => "EAN13",
        BarcodeSymbology.Ean8 => "EAN8",
        BarcodeSymbology.UpcA => "UPCA",
        BarcodeSymbology.Code128 => "CODE128",
        _ => "INTERNAL",
    };

    public static bool TryParse(string? wire, out BarcodeSymbology symbology)
    {
        switch (wire?.Trim().ToUpperInvariant().Replace("_", string.Empty, StringComparison.Ordinal))
        {
            case "EAN13": symbology = BarcodeSymbology.Ean13; return true;
            case "EAN8": symbology = BarcodeSymbology.Ean8; return true;
            case "UPCA": symbology = BarcodeSymbology.UpcA; return true;
            case "CODE128": symbology = BarcodeSymbology.Code128; return true;
            case "INTERNAL": symbology = BarcodeSymbology.Internal; return true;
            default: symbology = default; return false;
        }
    }
}
