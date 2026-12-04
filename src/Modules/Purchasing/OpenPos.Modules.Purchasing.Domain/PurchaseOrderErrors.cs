// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Domain;

/// <summary>Catalog of the expected errors of the purchase order aggregate (the codes are those of Annex C of the spec).</summary>
public static class PurchaseOrderErrors
{
    /// <summary>The order does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound() => Error.NotFound("Purchase order not found");

    /// <summary>The status of the order does not allow the action.</summary>
    /// <param name="action">What was attempted.</param>
    /// <param name="status">The current status.</param>
    /// <returns>PO_NOT_EDITABLE.</returns>
    public static Error NotEditable(string action, PurchaseOrderStatus status) =>
        Error.From(ErrorCodes.PoNotEditable, detail: $"cannot {action} a purchase order that is {Wire(status)}");

    /// <summary>An order with received goods cannot be cancelled.</summary>
    /// <returns>PO_NOT_EDITABLE.</returns>
    public static Error HasReceipts() =>
        Error.From(ErrorCodes.PoNotEditable, detail: "cannot cancel a purchase order that already received goods; close it instead");

    /// <summary>The order cannot receive goods.</summary>
    /// <param name="status">The current status.</param>
    /// <returns>PO_NOT_RECEIVABLE.</returns>
    public static Error NotReceivable(PurchaseOrderStatus status) =>
        Error.From(ErrorCodes.PoNotReceivable, detail: $"a purchase order that is {Wire(status)} cannot receive goods; it must be APPROVED or PARTIALLY_RECEIVED");

    /// <summary>An order needs between one and the maximum number of lines.</summary>
    /// <param name="max">The maximum.</param>
    /// <returns>VALIDATION_FAILED on <c>lines</c>.</returns>
    public static Error LinesOutOfRange(int max) => Error.Validation("lines", $"between 1 and {max} lines are required", "out_of_range");

    /// <summary>A line has no variant.</summary>
    /// <param name="index">Zero-based index of the line.</param>
    /// <returns>VALIDATION_FAILED on <c>lines[index].variant_id</c>.</returns>
    public static Error VariantRequired(int index) => Error.Validation($"lines[{index}].variant_id", "is required", "required");

    /// <summary>A variant appears twice.</summary>
    /// <param name="index">Zero-based index of the repeated line.</param>
    /// <returns>VALIDATION_FAILED on <c>lines[index].variant_id</c>.</returns>
    public static Error VariantRepeated(int index) => Error.Validation($"lines[{index}].variant_id", "each variant can appear once", "duplicate");

    /// <summary>A quantity is not positive or has more than three decimals.</summary>
    /// <param name="index">Zero-based index of the line.</param>
    /// <returns>INVALID_QUANTITY.</returns>
    public static Error InvalidQuantity(int index) =>
        Error.From(ErrorCodes.InvalidQuantity, detail: $"lines[{index}].quantity_ordered must be greater than zero with at most 3 decimals");

    /// <summary>A unit cost is negative or has more than four decimals.</summary>
    /// <param name="index">Zero-based index of the line.</param>
    /// <returns>VALIDATION_FAILED on <c>lines[index].unit_cost</c>.</returns>
    public static Error InvalidCost(int index) => Error.Validation($"lines[{index}].unit_cost", "must be zero or more with at most 4 decimals", "invalid");

    /// <summary>A note is longer than 500 characters.</summary>
    /// <returns>VALIDATION_FAILED on <c>note</c>.</returns>
    public static Error NoteTooLong() => Error.Validation("note", "must have at most 500 characters", "too_long");

    /// <summary>The status filter is not a purchase order status.</summary>
    /// <returns>VALIDATION_FAILED on <c>status</c>.</returns>
    public static Error InvalidStatusFilter() => Error.Validation("status", "must be DRAFT, APPROVED, PARTIALLY_RECEIVED, RECEIVED, CANCELLED or CLOSED", "invalid");

    /// <summary>The branch does not exist.</summary>
    /// <param name="field">Request field that named it.</param>
    /// <returns>VALIDATION_FAILED on the field.</returns>
    public static Error UnknownBranch(string field) => Error.Validation(field, "unknown branch", "unknown_branch");

    /// <summary>The supplier does not exist.</summary>
    /// <param name="field">Request field that named it.</param>
    /// <returns>VALIDATION_FAILED on the field.</returns>
    public static Error UnknownSupplier(string field) => Error.Validation(field, "unknown supplier", "unknown_supplier");

    /// <summary>The variant does not exist, was deleted or its stock is not tracked.</summary>
    /// <param name="index">Zero-based index of the line.</param>
    /// <returns>VALIDATION_FAILED on <c>lines[index].variant_id</c>.</returns>
    public static Error UnknownVariant(int index) => Error.Validation($"lines[{index}].variant_id", "unknown variant", "unknown_variant");

    /// <summary>The variant does not track stock, so it cannot be bought into stock.</summary>
    /// <param name="sku">SKU of the variant.</param>
    /// <returns>NOT_TRACKED.</returns>
    public static Error NotTracked(string sku) => Error.From(ErrorCodes.NotTracked, detail: $"The variant {sku} does not track stock");

    private static string Wire(PurchaseOrderStatus status) => PurchaseOrderStatuses.ToWire(status);
}
