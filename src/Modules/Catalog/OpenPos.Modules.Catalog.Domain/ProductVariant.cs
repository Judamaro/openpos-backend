// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>What is scanned, priced and stocked. The MVP has exactly one (default) variant per product.</summary>
public sealed class ProductVariant : AggregateRoot<Guid>
{
    /// <summary>The largest price or cost a variant may have.</summary>
    public const decimal MaxMoney = 999_999_999_999_999m;

    private readonly List<VariantBarcode> _barcodes = [];
    private readonly List<VariantOptionValue> _optionValues = [];

    /// <summary>Required by Entity Framework Core.</summary>
    private ProductVariant()
    {
    }

    /// <summary>Gets the product the variant belongs to.</summary>
    public Guid ProductId { get; private set; }

    /// <summary>Gets the SKU.</summary>
    public string Sku { get; private set; } = string.Empty;

    /// <summary>Gets the suffix appended to the product name, or null.</summary>
    public string? NameSuffix { get; private set; }

    /// <summary>Gets the selling price.</summary>
    public decimal Price { get; private set; }

    /// <summary>Gets the cost.</summary>
    public decimal Cost { get; private set; }

    /// <summary>Gets a value indicating whether this is the default variant of its product.</summary>
    public bool IsDefault { get; private set; }

    /// <summary>Gets the quantity under which the variant raises a low-stock alert, or null for none.</summary>
    public decimal? LowStockThreshold { get; private set; }

    /// <summary>Gets the lifecycle status.</summary>
    public ItemStatus Status { get; private set; } = ItemStatus.Active;

    /// <summary>Gets the instant the variant was soft-deleted, or null while it is live.</summary>
    public DateTimeOffset? DeletedAt { get; private set; }

    /// <summary>Gets the barcodes of the variant.</summary>
    public IReadOnlyList<VariantBarcode> Barcodes => _barcodes;

    /// <summary>Gets the value of the variant on each option axis (empty for a product without options).</summary>
    public IReadOnlyList<VariantOptionValue> OptionValues => _optionValues;

    /// <summary>Creates the default variant of a product.</summary>
    /// <param name="productId">The product.</param>
    /// <param name="sku">The SKU.</param>
    /// <param name="price">The selling price.</param>
    /// <param name="cost">The cost.</param>
    /// <param name="allowZeroPrice">Whether a zero price is allowed.</param>
    /// <param name="lowStockThreshold">The low-stock threshold, or null for none.</param>
    /// <param name="nameSuffix">The name suffix, or null.</param>
    /// <param name="id">A client-supplied id, or null to generate one.</param>
    /// <returns>The variant, or the validation error.</returns>
    public static Result<ProductVariant> CreateDefault(Guid productId, string sku, decimal price, decimal cost, bool allowZeroPrice, decimal? lowStockThreshold, string? nameSuffix = null, Guid? id = null) =>
        Build(productId, sku, price, cost, allowZeroPrice, lowStockThreshold, nameSuffix, id, isDefault: true);

    /// <summary>Creates an additional (non-default) variant of a product that has options.</summary>
    /// <param name="productId">The product.</param>
    /// <param name="sku">The SKU.</param>
    /// <param name="price">The selling price.</param>
    /// <param name="cost">The cost.</param>
    /// <param name="allowZeroPrice">Whether a zero price is allowed.</param>
    /// <param name="lowStockThreshold">The low-stock threshold, or null for none.</param>
    /// <param name="selections">The value of each option axis; the name suffix is derived from them.</param>
    /// <returns>The variant, or the validation error.</returns>
    public static Result<ProductVariant> CreateWithOptions(Guid productId, string sku, decimal price, decimal cost, bool allowZeroPrice, decimal? lowStockThreshold, IReadOnlyList<OptionSelection> selections)
    {
        var created = Build(productId, sku, price, cost, allowZeroPrice, lowStockThreshold, VariantCombinations.Suffix(selections), null, isDefault: false);
        if (created.IsSuccess)
        {
            created.Value.AssignOptionValues(selections);
        }

        return created;
    }

    private static Result<ProductVariant> Build(Guid productId, string sku, decimal price, decimal cost, bool allowZeroPrice, decimal? lowStockThreshold, string? nameSuffix, Guid? id, bool isDefault)
    {
        var validated = ValidateMoney(price, cost, allowZeroPrice);
        if (validated.IsFailure)
        {
            return validated.Error;
        }

        var skuResult = CheckSku(sku);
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
            IsDefault = isDefault,
        };
        var threshold = variant.ApplyThreshold(Patchable<decimal?>.Of(lowStockThreshold));
        return threshold.IsFailure ? threshold.Error : variant;
    }

    /// <summary>Validates and normalizes a SKU.</summary>
    /// <param name="sku">The raw SKU.</param>
    /// <returns>The normalized SKU, or the validation error.</returns>
    public static Result<string> CheckSku(string? sku)
    {
        var created = SharedKernel.ValueObjects.Sku.Create(sku);
        return created.IsFailure ? created.Error : created.Value.Value;
    }

    /// <summary>Validates a price and a cost.</summary>
    /// <param name="price">The selling price.</param>
    /// <param name="cost">The cost.</param>
    /// <param name="allowZeroPrice">Whether a zero price is allowed.</param>
    /// <returns>Success, or the validation error (ZERO_PRICE_NOT_ALLOWED for a disallowed zero price).</returns>
    public static Result ValidateMoney(decimal price, decimal cost, bool allowZeroPrice)
    {
        if (price < 0 || price > MaxMoney || decimal.Round(price, 4) != price)
        {
            return ProductErrors.InvalidPrice();
        }

        if (cost < 0 || cost > MaxMoney || decimal.Round(cost, 4) != cost)
        {
            return ProductErrors.InvalidCost();
        }

        return price == 0 && !allowZeroPrice
            ? ProductErrors.ZeroPriceNotAllowed()
            : Result.Success();
    }

    /// <summary>Updates SKU, name suffix and low-stock threshold; prices go through <see cref="ChangePrice"/>.</summary>
    /// <param name="patch">The fields to change.</param>
    /// <returns>The names of the fields that changed, or the validation error.</returns>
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
    /// <param name="newPrice">The new selling price.</param>
    /// <param name="newCost">The new cost, or null to keep the current one.</param>
    /// <param name="allowZeroPrice">Whether a zero price is allowed.</param>
    /// <param name="reason">The reason for the change, if any.</param>
    /// <param name="changedBy">The user making the change, if known.</param>
    /// <param name="now">The instant of the change.</param>
    /// <returns>The history row, null when nothing changed, or the validation error.</returns>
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
    /// <param name="barcodes">The complete set of barcodes of the variant.</param>
    /// <returns>Success, or the duplicate-barcode error.</returns>
    public Result SetBarcodes(IReadOnlyList<Barcode> barcodes)
    {
        if (barcodes.Select(barcode => barcode.Value).Distinct(StringComparer.Ordinal).Count() != barcodes.Count)
        {
            return ProductErrors.DuplicateBarcode();
        }

        _barcodes.RemoveAll(existing => barcodes.All(barcode => barcode.Value != existing.Code));
        foreach (var barcode in barcodes.Where(candidate => _barcodes.All(existing => existing.Code != candidate.Value)))
        {
            _barcodes.Add(new VariantBarcode(Id, barcode.Value, barcode.Symbology));
        }

        return Result.Success();
    }

    /// <summary>Adds a barcode to the variant; nothing happens when it is already present.</summary>
    /// <param name="barcode">The barcode to add.</param>
    /// <returns>Success.</returns>
    public Result AddBarcode(Barcode barcode) =>
        _barcodes.Any(existing => existing.Code == barcode.Value)
            ? Result.Success()
            : SetBarcodes([.. _barcodes.Select(existing => new Barcode(existing.Code, existing.Symbology)), barcode]);

    /// <summary>Archives the variant (the product archive goes through here too; the default and last-active rules live in <see cref="CanArchive"/>).</summary>
    public void Archive() => Status = ItemStatus.Archived;

    /// <summary>Restores the variant.</summary>
    public void Restore() => Status = ItemStatus.Active;

    /// <summary>Checks the rules of archiving a single variant of a product (CAT-02 RN-7).</summary>
    /// <param name="activeSiblings">The other variants of the product that are active and not deleted.</param>
    /// <returns>Success, VARIANT_IS_DEFAULT for the default variant or LAST_ACTIVE_VARIANT when no other variant is active.</returns>
    public Result CanArchive(int activeSiblings) =>
        IsDefault ? ProductErrors.VariantIsDefault() : activeSiblings == 0 ? ProductErrors.LastActiveVariant() : Result.Success();

    /// <summary>Marks the variant as the default one of its product; it must be active.</summary>
    /// <returns>Success, or VARIANT_INACTIVE when the variant is archived.</returns>
    public Result MakeDefault()
    {
        if (Status != ItemStatus.Active)
        {
            return ProductErrors.VariantNotActive();
        }

        IsDefault = true;
        return Result.Success();
    }

    /// <summary>Clears the default flag (another variant became the default).</summary>
    public void LoseDefault() => IsDefault = false;

    /// <summary>The combination of the variant as a uniqueness key.</summary>
    /// <returns>The key; empty for a variant without option values.</returns>
    public string CombinationKey() => VariantCombinations.Key(_optionValues.Select(item => item.ValueId));

    /// <summary>Sets the value of every option axis and derives the name suffix from them.</summary>
    /// <param name="selections">The value of each axis.</param>
    /// <returns>True when the values or the suffix changed.</returns>
    public bool AssignOptionValues(IReadOnlyList<OptionSelection> selections)
    {
        var changed = false;
        foreach (var selection in selections)
        {
            var current = _optionValues.FirstOrDefault(item => item.OptionId == selection.Option.Id);
            if (current is null)
            {
                _optionValues.Add(new VariantOptionValue(Id, selection.Option.Id, selection.Value.Id));
                changed = true;
            }
            else if (current.ValueId != selection.Value.Id)
            {
                current.ValueId = selection.Value.Id;
                changed = true;
            }
        }

        changed |= SetDerivedSuffix(VariantCombinations.Suffix(selections));
        return changed;
    }

    /// <summary>Removes the option values of the variant (the options of the product were removed) and clears the derived suffix.</summary>
    /// <returns>The rows removed, for the persistence layer.</returns>
    public IReadOnlyList<VariantOptionValue> ClearOptionValues()
    {
        var removed = _optionValues.ToList();
        _optionValues.Clear();
        SetDerivedSuffix(null);
        return removed;
    }

    /// <summary>Recomputes the name suffix from the current option values after a value was renamed.</summary>
    /// <param name="selections">The current selection of the variant.</param>
    /// <returns>True when the suffix changed.</returns>
    public bool RefreshSuffix(IReadOnlyList<OptionSelection> selections) => SetDerivedSuffix(VariantCombinations.Suffix(selections));

    private bool SetDerivedSuffix(string? suffix)
    {
        if (NameSuffix == suffix)
        {
            return false;
        }

        NameSuffix = suffix;
        return true;
    }

    /// <summary>Marks the variant as deleted and releases its barcodes.</summary>
    /// <param name="now">The deletion instant.</param>
    public void SoftDelete(DateTimeOffset now)
    {
        DeletedAt = now;
        _barcodes.Clear();
        _optionValues.Clear();
    }

    private Result ApplyThreshold(Patchable<decimal?> threshold)
    {
        if (threshold.Value is { } value && (value < 0 || value > 999_999_999_999m || decimal.Round(value, 3) != value))
        {
            return ProductErrors.InvalidLowStockThreshold();
        }

        LowStockThreshold = threshold.Value;
        return Result.Success();
    }
}
