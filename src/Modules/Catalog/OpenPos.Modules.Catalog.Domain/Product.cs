// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>The thing being described (name, brand, category, tax, stock policy). What is scanned and priced is its <see cref="ProductVariant"/>.</summary>
public sealed class Product : AggregateRoot<Guid>
{
    /// <summary>The units a product sold by weight may use.</summary>
    public static readonly IReadOnlyList<string> WeightUnits = ["kg", "g", "lb", "L"];

    /// <summary>Required by Entity Framework Core.</summary>
    private Product()
    {
    }

    /// <summary>Gets the category, or null for none.</summary>
    public Guid? CategoryId { get; private set; }

    /// <summary>Gets the name, 1 to 200 characters.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets the description.</summary>
    public string? Description { get; private set; }

    /// <summary>Gets the brand.</summary>
    public string? Brand { get; private set; }

    /// <summary>Gets the tax profile, or null to inherit.</summary>
    public Guid? TaxProfileId { get; private set; }

    /// <summary>Gets a value indicating whether the stock of the product is tracked.</summary>
    public bool TrackStock { get; private set; } = true;

    /// <summary>Gets whether the product is sold by unit or by weight.</summary>
    public SellBy SellBy { get; private set; }

    /// <summary>Gets the unit of measure.</summary>
    public string Uom { get; private set; } = "unit";

    /// <summary>Gets a value indicating whether a zero price is allowed.</summary>
    public bool AllowZeroPrice { get; private set; }

    /// <summary>Gets a value indicating whether the stock may go negative.</summary>
    public bool AllowNegativeStock { get; private set; }

    /// <summary>Gets a value indicating whether discounts are blocked for the product.</summary>
    public bool NoDiscount { get; private set; }

    /// <summary>Gets the image asset, or null for none.</summary>
    public Guid? ImageAssetId { get; private set; }

    /// <summary>Gets the lifecycle status.</summary>
    public ItemStatus Status { get; private set; } = ItemStatus.Active;

    /// <summary>Gets the instant the product was soft-deleted, or null while it is live.</summary>
    public DateTimeOffset? DeletedAt { get; private set; }

    /// <summary>Creates a product, validating every field.</summary>
    /// <param name="draft">The data of the product.</param>
    /// <returns>The product, or the validation error.</returns>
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
    /// <param name="patch">The fields to change.</param>
    /// <returns>The names of the fields that changed, or the validation error.</returns>
    public Result<IReadOnlyList<string>> Update(ProductPatch patch) => Apply(patch);

    /// <summary>Archives the product; nothing happens when it is already archived.</summary>
    /// <returns>Success.</returns>
    public Result Archive()
    {
        if (Status == ItemStatus.Active)
        {
            Status = ItemStatus.Archived;
            Raise(new ProductArchivedDomainEvent(Id));
        }

        return Result.Success();
    }

    /// <summary>Restores an archived product; nothing happens when it is active.</summary>
    /// <returns>Success.</returns>
    public Result Restore()
    {
        if (Status == ItemStatus.Archived)
        {
            Status = ItemStatus.Active;
            Raise(new ProductRestoredDomainEvent(Id));
        }

        return Result.Success();
    }

    /// <summary>Marks the product as deleted.</summary>
    /// <param name="now">The deletion instant.</param>
    public void SoftDelete(DateTimeOffset now) => DeletedAt = now;

    private static string NormalizeUom(string uom)
    {
        var trimmed = uom.Trim();
        return trimmed.Equals("l", StringComparison.OrdinalIgnoreCase) && trimmed.Length == 1 ? "L" : trimmed.ToLowerInvariant() is var lower && WeightUnits.Contains(lower) ? lower : trimmed;
    }

    private static string? Clean(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim() is { } trimmed && trimmed.Length > max ? trimmed : value.Trim();

    private static void Set<T>(List<string> changed, string field, T current, T next, Action<T> assign)
    {
        if (!EqualityComparer<T>.Default.Equals(current, next))
        {
            assign(next);
            changed.Add(field);
        }
    }

    private Result<IReadOnlyList<string>> Apply(ProductPatch patch)
    {
        var name = patch.Name is null ? Name : patch.Name.Trim();
        if (name.Length is 0 or > 200)
        {
            return ProductErrors.InvalidName();
        }

        var sellBy = patch.SellBy ?? SellBy;
        var uom = NormalizeUom(patch.Uom ?? Uom);
        if (sellBy == SellBy.Weight && !WeightUnits.Contains(uom))
        {
            return ProductErrors.InvalidWeightUnit();
        }

        if (uom.Length is 0 or > 10)
        {
            return ProductErrors.InvalidUomLength();
        }

        var description = patch.Description.IsSet ? Clean(patch.Description.Value, 2000) : Description;
        var brand = patch.Brand.IsSet ? Clean(patch.Brand.Value, 100) : Brand;
        if ((patch.Description.IsSet && patch.Description.Value is { Length: > 2000 }) || (patch.Brand.IsSet && patch.Brand.Value is { Length: > 100 }))
        {
            return ProductErrors.TextTooLong(patch.Brand.IsSet && patch.Brand.Value is { Length: > 100 } ? "brand" : "description");
        }

        var changed = new List<string>();
        Set(changed, "name", Name, name, value => Name = value);
        Set(changed, "description", Description, description, value => Description = value);
        Set(changed, "brand", Brand, brand, value => Brand = value);
        Set(changed, "category_id", CategoryId, patch.CategoryId.IsSet ? patch.CategoryId.Value : CategoryId, value => CategoryId = value);
        Set(changed, "tax_profile_id", TaxProfileId, patch.TaxProfileId.IsSet ? patch.TaxProfileId.Value : TaxProfileId, value => TaxProfileId = value);
        Set(changed, "track_stock", TrackStock, patch.TrackStock ?? TrackStock, value => TrackStock = value);
        Set(changed, "sell_by", SellBy, sellBy, value => SellBy = value);
        Set(changed, "uom", Uom, uom, value => Uom = value);
        Set(changed, "allow_zero_price", AllowZeroPrice, patch.AllowZeroPrice ?? AllowZeroPrice, value => AllowZeroPrice = value);
        Set(changed, "allow_negative_stock", AllowNegativeStock, patch.AllowNegativeStock ?? AllowNegativeStock, value => AllowNegativeStock = value);
        Set(changed, "no_discount", NoDiscount, patch.NoDiscount ?? NoDiscount, value => NoDiscount = value);
        Set(changed, "image_asset_id", ImageAssetId, patch.ImageAssetId.IsSet ? patch.ImageAssetId.Value : ImageAssetId, value => ImageAssetId = value);
        return changed;
    }
}
