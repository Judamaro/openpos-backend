// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>Catalog of the expected errors of the stock level and of the stock ledger operations around it (the codes are those of Annex C of the spec).</summary>
public static class StockLevelErrors
{
    /// <summary>The quantity of a movement is zero or has more than three decimals.</summary>
    /// <returns>INVALID_QUANTITY.</returns>
    public static Error InvalidQuantity() =>
        Error.From(ErrorCodes.InvalidQuantity, detail: "the quantity must be non-zero with at most 3 decimals");

    /// <summary>The sign of the quantity is not the one the movement type requires.</summary>
    /// <param name="type">The movement type.</param>
    /// <param name="quantity">The rejected quantity.</param>
    /// <returns>INVALID_QUANTITY.</returns>
    public static Error SignNotAllowed(MovementType type, decimal quantity) =>
        Error.From(ErrorCodes.InvalidQuantity, detail: $"a {type} movement cannot have the sign of {quantity}");

    /// <summary>An entry has no unit cost or a negative one.</summary>
    /// <returns>VALIDATION_FAILED on <c>unit_cost</c>.</returns>
    public static Error UnitCostRequired() =>
        Error.Validation("unit_cost", "an entry needs a unit cost of zero or more");

    /// <summary>The exit would leave the available quantity below zero and the variant does not allow negative stock (D-05).</summary>
    /// <param name="requested">The quantity requested (positive).</param>
    /// <param name="available">The quantity available.</param>
    /// <returns>INSUFFICIENT_STOCK.</returns>
    public static Error InsufficientStock(decimal requested, decimal available) =>
        Error.From(ErrorCodes.InsufficientStock, detail: $"requested {requested}, available {available}");

    /// <summary>The branch threshold override is negative or has more than three decimals.</summary>
    /// <returns>VALIDATION_FAILED on <c>low_stock_threshold</c>.</returns>
    public static Error InvalidThreshold() =>
        Error.Validation("low_stock_threshold", "must be zero or more with at most 3 decimals");

    /// <summary>The threshold PATCH body does not say what to do with the override.</summary>
    /// <returns>VALIDATION_FAILED on <c>low_stock_threshold</c>.</returns>
    public static Error ThresholdRequired() =>
        Error.Validation("low_stock_threshold", "is required (a number, or null to clear the branch override)", "required");

    /// <summary>Neither the request nor the caller's token names a branch.</summary>
    /// <returns>VALIDATION_FAILED on <c>branch_id</c>.</returns>
    public static Error BranchRequired() =>
        Error.Validation("branch_id", "branch_id is required (the token carries no branch)", "required");

    /// <summary>A posting request carries no movement.</summary>
    /// <returns>VALIDATION_FAILED on <c>lines</c>.</returns>
    public static Error LinesRequired() =>
        Error.Validation("lines", "at least one line is required", "required");

    /// <summary>The variant does not exist.</summary>
    /// <param name="variantId">The missing variant.</param>
    /// <returns>NOT_FOUND.</returns>
    public static Error VariantNotFound(Guid variantId) => Error.NotFound($"Variant {variantId} not found");

    /// <summary>The variant does not exist or was deleted.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error VariantNotFound() => Error.NotFound("Variant not found");

    /// <summary>The variant was deleted and cannot take part in an adjustment.</summary>
    /// <param name="sku">SKU of the variant.</param>
    /// <returns>VARIANT_INACTIVE.</returns>
    public static Error VariantDeleted(string sku) => Error.From(ErrorCodes.VariantInactive, detail: $"{sku} was deleted");

    /// <summary>The variant does not track stock.</summary>
    /// <param name="sku">SKU of the variant.</param>
    /// <returns>NOT_TRACKED.</returns>
    public static Error NotTracked(string sku) => Error.From(ErrorCodes.NotTracked, detail: $"{sku} does not track stock");

    /// <summary>Several variants of one posting cannot be served.</summary>
    /// <param name="detail">Human-readable list of the affected variants.</param>
    /// <param name="variants">The affected variants, rendered in the <c>variants</c> extension of the problem.</param>
    /// <returns>INSUFFICIENT_STOCK with the <c>variants</c> extension.</returns>
    public static Error InsufficientStockOfVariants(string detail, object variants) =>
        Error.From(ErrorCodes.InsufficientStock, detail: detail).WithExtension("variants", variants);

    /// <summary>A sale sent to the stock contract has no lines.</summary>
    /// <returns>VALIDATION_FAILED on <c>lines</c>.</returns>
    public static Error SaleLinesRequired() => Error.Validation("lines", "a sale needs at least one line", "required");

    /// <summary>A sale line has a non-positive quantity or more than three decimals.</summary>
    /// <param name="index">Zero-based index of the line.</param>
    /// <returns>VALIDATION_FAILED on <c>lines[index].quantity</c>.</returns>
    public static Error InvalidSaleQuantity(int index) =>
        Error.Validation($"lines[{index}].quantity", "must be greater than zero with at most 3 decimals", ErrorCodes.InvalidQuantity);

    /// <summary>A purchase receipt line has a negative cost or more than four decimals.</summary>
    /// <param name="index">Zero-based index of the line.</param>
    /// <returns>VALIDATION_FAILED on <c>lines[index].unit_cost</c>.</returns>
    public static Error InvalidPurchaseCost(int index) =>
        Error.Validation($"lines[{index}].unit_cost", "must be zero or more with at most 4 decimals");
}
