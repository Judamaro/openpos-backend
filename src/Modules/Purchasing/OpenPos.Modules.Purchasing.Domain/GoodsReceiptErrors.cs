// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Domain;

/// <summary>Catalog of the expected errors of the goods receipt aggregate (the codes are those of Annex C of the spec).</summary>
public static class GoodsReceiptErrors
{
    /// <summary>The receipt does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound() => Error.NotFound("Goods receipt not found");

    /// <summary>The status of the receipt does not allow the action.</summary>
    /// <param name="action">What was attempted.</param>
    /// <param name="status">The current status.</param>
    /// <returns>RECEIPT_NOT_EDITABLE.</returns>
    public static Error NotEditable(string action, ReceiptStatus status) =>
        Error.From(ErrorCodes.ReceiptNotEditable, detail: $"cannot {action} a goods receipt that is {status.ToString().ToUpperInvariant()}");

    /// <summary>A receipt takes between one and the maximum number of lines.</summary>
    /// <param name="max">The maximum.</param>
    /// <returns>VALIDATION_FAILED on <c>lines</c>.</returns>
    public static Error LinesOutOfRange(int max) => Error.Validation("lines", $"between 1 and {max} lines are required", "out_of_range");

    /// <summary>A receipt with nothing received cannot be posted.</summary>
    /// <returns>VALIDATION_FAILED on <c>lines</c>.</returns>
    public static Error NothingReceived() => Error.Validation("lines", "at least one line must have a quantity greater than zero", "required");

    /// <summary>A line of a receipt against an order has no order line.</summary>
    /// <param name="index">Zero-based index of the line.</param>
    /// <returns>VALIDATION_FAILED on <c>lines[index].po_line_id</c>.</returns>
    public static Error PoLineRequired(int index) => Error.Validation($"lines[{index}].po_line_id", "is required", "required");

    /// <summary>A line names a purchase order line that is not part of the order.</summary>
    /// <param name="poLineId">The line named.</param>
    /// <returns>VALIDATION_FAILED on <c>lines</c>.</returns>
    public static Error UnknownOrderLine(Guid poLineId) => Error.Validation("lines", $"{poLineId} is not a line of the purchase order", "unknown_line");

    /// <summary>The same order line or variant appears twice.</summary>
    /// <param name="index">Zero-based index of the repeated line.</param>
    /// <returns>VALIDATION_FAILED on <c>lines[index]</c>.</returns>
    public static Error LineRepeated(int index) => Error.Validation($"lines[{index}]", "each order line or variant can appear once", "duplicate");

    /// <summary>A line of a direct receipt has no variant.</summary>
    /// <param name="index">Zero-based index of the line.</param>
    /// <returns>VALIDATION_FAILED on <c>lines[index].variant_id</c>.</returns>
    public static Error VariantRequired(int index) => Error.Validation($"lines[{index}].variant_id", "is required", "required");

    /// <summary>A quantity is negative or has more than three decimals.</summary>
    /// <param name="index">Zero-based index of the line.</param>
    /// <returns>INVALID_QUANTITY.</returns>
    public static Error InvalidQuantity(int index) =>
        Error.From(ErrorCodes.InvalidQuantity, detail: $"lines[{index}].quantity must be zero or more with at most 3 decimals");

    /// <summary>A unit cost is negative or has more than four decimals.</summary>
    /// <param name="index">Zero-based index of the line.</param>
    /// <returns>VALIDATION_FAILED on <c>lines[index].unit_cost</c>.</returns>
    public static Error InvalidCost(int index) => Error.Validation($"lines[{index}].unit_cost", "must be zero or more with at most 4 decimals", "invalid");

    /// <summary>The supplier invoice number is longer than 40 characters.</summary>
    /// <returns>VALIDATION_FAILED on <c>supplier_invoice_number</c>.</returns>
    public static Error InvoiceNumberTooLong() => Error.Validation("supplier_invoice_number", "must have at most 40 characters", "too_long");

    /// <summary>A note is longer than 500 characters.</summary>
    /// <returns>VALIDATION_FAILED on <c>note</c>.</returns>
    public static Error NoteTooLong() => Error.Validation("note", "must have at most 500 characters", "too_long");

    /// <summary>The receipt takes the stock above what is pending and the receiver may not over-receive.</summary>
    /// <param name="over">The lines above their pending quantity.</param>
    /// <returns>OVER_RECEIPT_NOT_ALLOWED with the lines in the <c>lines</c> extension.</returns>
    public static Error OverReceiptNotAllowed(IReadOnlyList<OverReceiptLine> over) =>
        Error.From(
            ErrorCodes.OverReceiptNotAllowed,
            detail: $"{over.Count} line(s) exceed the pending quantity; purchasing.receipts.over_receive or a supervisor override is required")
            .WithExtension(
                "lines",
                over.Select(line => new { po_line_id = line.PoLineId, variant_id = line.VariantId, pending = line.Pending.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture), received = line.Received.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) }).ToList());

    /// <summary>The status filter is not a receipt status.</summary>
    /// <returns>VALIDATION_FAILED on <c>status</c>.</returns>
    public static Error InvalidStatusFilter() => Error.Validation("status", "must be DRAFT, POSTED or CANCELLED", "invalid");

    /// <summary>The receipt names a purchase order that does not exist.</summary>
    /// <returns>VALIDATION_FAILED on <c>purchase_order_id</c>.</returns>
    public static Error UnknownOrder() => Error.Validation("purchase_order_id", "unknown purchase order", "unknown_order");

    /// <summary>A direct receipt needs a supplier.</summary>
    /// <returns>VALIDATION_FAILED on <c>supplier_id</c>.</returns>
    public static Error SupplierRequired() => Error.Validation("supplier_id", "is required for a receipt without a purchase order", "required");

    /// <summary>A receipt without a purchase order is not allowed for the caller.</summary>
    /// <returns>FORBIDDEN.</returns>
    public static Error DirectNotAllowed() => Error.From(ErrorCodes.Forbidden, detail: "purchasing.receipts.direct");
}
