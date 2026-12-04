// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>Catalog of the expected errors of products, variants, SKUs and barcodes (the codes are those of Annex C of the spec).</summary>
public static class ProductErrors
{
    /// <summary>The product does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound() => Error.NotFound("Product not found");

    /// <summary>The variant does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error VariantNotFound() => Error.NotFound("Variant not found");

    /// <summary>The product name is empty or longer than 200 characters.</summary>
    /// <returns>VALIDATION_FAILED on <c>name</c>.</returns>
    public static Error InvalidName() => Error.Validation("name", "must be 1 to 200 characters");

    /// <summary>A product sold by weight uses a unit that is not a weight or volume unit.</summary>
    /// <returns>VALIDATION_FAILED on <c>uom</c>.</returns>
    public static Error InvalidWeightUnit() => Error.Validation("uom", "products sold by weight use kg, g, lb or L", "invalid_uom");

    /// <summary>The unit of measure is empty or longer than 10 characters.</summary>
    /// <returns>VALIDATION_FAILED on <c>uom</c>.</returns>
    public static Error InvalidUomLength() => Error.Validation("uom", "must be 1 to 10 characters", "invalid_uom");

    /// <summary>A free-text field exceeds its maximum length.</summary>
    /// <param name="field">The field, <c>brand</c> or <c>description</c>.</param>
    /// <returns>VALIDATION_FAILED on <paramref name="field"/>.</returns>
    public static Error TextTooLong(string field) => Error.Validation(field, "is too long");

    /// <summary>The price is negative, too large or has more than four decimals.</summary>
    /// <returns>VALIDATION_FAILED on <c>price</c>.</returns>
    public static Error InvalidPrice() => Error.Validation("price", "must be between 0 and 999999999999999 with at most 4 decimals");

    /// <summary>The cost is negative, too large or has more than four decimals.</summary>
    /// <returns>VALIDATION_FAILED on <c>cost</c>.</returns>
    public static Error InvalidCost() => Error.Validation("cost", "must be between 0 and 999999999999999 with at most 4 decimals");

    /// <summary>A zero price needs the product to allow it.</summary>
    /// <returns>ZERO_PRICE_NOT_ALLOWED.</returns>
    public static Error ZeroPriceNotAllowed() =>
        Error.From(ErrorCodes.ZeroPriceNotAllowed, detail: "The product does not allow a zero price (allow_zero_price)");

    /// <summary>Zero prices cannot be disallowed while the variant price is zero.</summary>
    /// <returns>ZERO_PRICE_NOT_ALLOWED.</returns>
    public static Error VariantPriceIsZero() =>
        Error.From(ErrorCodes.ZeroPriceNotAllowed, detail: "The variant price is zero; change the price before disallowing zero prices");

    /// <summary>The low-stock threshold is negative, too large or has more than three decimals.</summary>
    /// <returns>VALIDATION_FAILED on <c>low_stock_threshold</c>.</returns>
    public static Error InvalidLowStockThreshold() =>
        Error.Validation("low_stock_threshold", "must be a non-negative quantity with at most 3 decimals");

    /// <summary>The same barcode is listed twice for one variant.</summary>
    /// <returns>VALIDATION_FAILED on <c>barcodes</c>.</returns>
    public static Error DuplicateBarcode() => Error.Validation("barcodes", "the same code is listed twice", "duplicate_barcode");

    /// <summary>The barcode symbology is not one of the supported ones.</summary>
    /// <param name="symbology">The symbology as received.</param>
    /// <returns>VALIDATION_FAILED on <c>barcodes</c>.</returns>
    public static Error UnknownSymbology(string symbology) => Error.Validation("barcodes", $"unknown symbology '{symbology}'", "invalid_symbology");

    /// <summary>The SKU is already used by another variant.</summary>
    /// <param name="sku">The SKU that clashes.</param>
    /// <returns>SKU_TAKEN.</returns>
    public static Error SkuTaken(string sku) => Error.From(ErrorCodes.SkuTaken, detail: $"The SKU {sku} is already in use");

    /// <summary>The SKU is already in use; raised by the unique index when two requests race.</summary>
    /// <returns>SKU_TAKEN.</returns>
    public static Error SkuAlreadyInUse() => Error.From(ErrorCodes.SkuTaken, detail: "The SKU is already in use");

    /// <summary>Another variant already has the barcode.</summary>
    /// <param name="barcode">The barcode that clashes.</param>
    /// <param name="ownerSku">The SKU of the variant that owns the barcode.</param>
    /// <returns>BARCODE_TAKEN, with the SKU and the barcode as extensions.</returns>
    public static Error BarcodeTaken(string barcode, string ownerSku) =>
        Error.From(ErrorCodes.BarcodeTaken, detail: $"The barcode {barcode} already belongs to SKU {ownerSku}")
            .WithExtension("sku", ownerSku)
            .WithExtension("barcode", barcode);

    /// <summary>Another product already has the barcode; raised by the unique index when two requests race.</summary>
    /// <returns>BARCODE_TAKEN.</returns>
    public static Error BarcodeAlreadyOwned() => Error.From(ErrorCodes.BarcodeTaken, detail: "The barcode already belongs to another product");

    /// <summary>The client-supplied id is already used by another aggregate.</summary>
    /// <returns>VALIDATION_FAILED on <c>id</c>.</returns>
    public static Error IdTaken() => Error.Validation("id", "is already in use", "id_taken");

    /// <summary>The <c>filter[status]</c> query parameter is neither active nor archived.</summary>
    /// <returns>VALIDATION_FAILED on <c>filter[status]</c>.</returns>
    public static Error InvalidStatusFilter() => Error.Validation("filter[status]", "must be active or archived");

    /// <summary>The number or order of the option axes cannot change once options exist.</summary>
    /// <param name="reason">Why the change is refused.</param>
    /// <returns>OPTIONS_LOCKED.</returns>
    public static Error OptionsLocked(string reason) => Error.From(ErrorCodes.OptionsLocked, detail: $"The option axes are fixed: {reason}");

    /// <summary>A value that variants use cannot be removed.</summary>
    /// <param name="option">The option.</param>
    /// <param name="value">The value.</param>
    /// <returns>OPTION_VALUE_IN_USE.</returns>
    public static Error OptionValueInUse(string option, string value) =>
        Error.From(ErrorCodes.OptionValueInUse, detail: $"The value {value} of {option} is used by a variant")
            .WithExtension("option", option)
            .WithExtension("value", value);

    /// <summary>Another variant of the product has the same combination of option values.</summary>
    /// <param name="suffix">The combination, as a suffix.</param>
    /// <returns>VARIANT_COMBINATION_TAKEN.</returns>
    public static Error VariantCombinationTaken(string suffix) =>
        Error.From(ErrorCodes.VariantCombinationTaken, detail: $"A variant {suffix} already exists");

    /// <summary>The default variant cannot be archived.</summary>
    /// <returns>VARIANT_IS_DEFAULT.</returns>
    public static Error VariantIsDefault() => Error.From(ErrorCodes.VariantIsDefault, detail: "Make another variant the default before archiving this one");

    /// <summary>The last active variant of a product cannot be archived.</summary>
    /// <returns>LAST_ACTIVE_VARIANT.</returns>
    public static Error LastActiveVariant() => Error.From(ErrorCodes.LastActiveVariant, detail: "A product keeps at least one active variant; archive the product instead");

    /// <summary>The operation needs option axes and the product has none.</summary>
    /// <returns>PRODUCT_HAS_NO_OPTIONS.</returns>
    public static Error ProductHasNoOptions() => Error.From(ErrorCodes.ProductHasNoOptions, detail: "Define the options of the product first (PUT /products/{id}/options)");

    /// <summary>The product would exceed the maximum number of variants.</summary>
    /// <param name="current">The variants it has.</param>
    /// <param name="adding">The variants to add.</param>
    /// <returns>VARIANT_LIMIT_EXCEEDED.</returns>
    public static Error VariantLimitExceeded(int current, int adding) =>
        Error.From(ErrorCodes.VariantLimitExceeded, detail: $"A product has at most {VariantCombinations.MaxVariants} variants ({current} now, {adding} to add)");

    /// <summary>The name suffix of a variant of a product with options is derived from its values.</summary>
    /// <returns>VALIDATION_FAILED on <c>name_suffix</c>.</returns>
    public static Error SuffixIsDerived() => Error.Validation("name_suffix", "is derived from the option values in products with options", "derived");

    /// <summary>The variant is not active and cannot become the default.</summary>
    /// <returns>VARIANT_INACTIVE.</returns>
    public static Error VariantNotActive() => Error.From(ErrorCodes.VariantInactive, detail: "Only an active variant can be the default");
}
