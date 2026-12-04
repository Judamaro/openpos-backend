// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>Catalog of the expected errors of the stock transfer aggregate (the codes are those of Annex C of the spec).</summary>
public static class StockTransferErrors
{
    /// <summary>The transfer does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound() => Error.NotFound("Stock transfer not found");

    /// <summary>Origin and destination are the same branch.</summary>
    /// <returns>TRANSFER_SAME_BRANCH.</returns>
    public static Error SameBranch() => Error.From(ErrorCodes.TransferSameBranch, detail: "Origin and destination must be different branches");

    /// <summary>The status of the transfer does not allow the action.</summary>
    /// <param name="action">What was attempted.</param>
    /// <param name="status">The current status.</param>
    /// <returns>TRANSFER_NOT_EDITABLE.</returns>
    public static Error NotEditable(string action, TransferStatus status) =>
        Error.From(ErrorCodes.TransferNotEditable, detail: $"cannot {action} a transfer that is {status.ToString().ToUpperInvariant()}");

    /// <summary>A transfer needs between one and the maximum number of lines.</summary>
    /// <param name="max">The maximum.</param>
    /// <returns>VALIDATION_FAILED on <c>lines</c>.</returns>
    public static Error LinesOutOfRange(int max) => Error.Validation("lines", $"between 1 and {max} lines are required", "out_of_range");

    /// <summary>A line quantity is not positive or has more than three decimals.</summary>
    /// <param name="index">Zero-based index of the line.</param>
    /// <returns>INVALID_QUANTITY.</returns>
    public static Error InvalidLineQuantity(int index) =>
        Error.From(ErrorCodes.InvalidQuantity, detail: $"lines[{index}].quantity must be greater than zero with at most 3 decimals");

    /// <summary>A received quantity is negative or has more than three decimals.</summary>
    /// <param name="index">Zero-based index of the line.</param>
    /// <returns>INVALID_QUANTITY.</returns>
    public static Error InvalidReceivedQuantity(int index) =>
        Error.From(ErrorCodes.InvalidQuantity, detail: $"lines[{index}].quantity_received must be zero or more with at most 3 decimals");

    /// <summary>A line received more than was sent.</summary>
    /// <param name="index">Zero-based index of the line.</param>
    /// <param name="sent">Quantity sent.</param>
    /// <param name="received">Quantity reported.</param>
    /// <returns>TRANSFER_OVER_RECEIPT.</returns>
    public static Error OverReceipt(int index, decimal sent, decimal received) =>
        Error.From(ErrorCodes.TransferOverReceipt, detail: $"lines[{index}]: received {received:0.###} but only {sent:0.###} were sent");

    /// <summary>A receipt names a line that is not part of the transfer, or names one twice.</summary>
    /// <param name="index">Zero-based index of the receipt.</param>
    /// <returns>VALIDATION_FAILED on <c>lines[index].line_id</c>.</returns>
    public static Error UnknownLine(int index) =>
        Error.Validation($"lines[{index}].line_id", "is not a line of this transfer, or is repeated", "unknown_line");

    /// <summary>A line of the request has no variant.</summary>
    /// <param name="index">Zero-based index of the line.</param>
    /// <returns>VALIDATION_FAILED on <c>lines[index].variant_id</c>.</returns>
    public static Error VariantRequired(int index) => Error.Validation($"lines[{index}].variant_id", "is required", "required");

    /// <summary>The direction filter is not IN or OUT.</summary>
    /// <returns>VALIDATION_FAILED on <c>direction</c>.</returns>
    public static Error InvalidDirection() => Error.Validation("direction", "must be IN or OUT", "invalid_direction");

    /// <summary>The branch does not exist.</summary>
    /// <param name="field">Request field that named it.</param>
    /// <returns>VALIDATION_FAILED on the field.</returns>
    public static Error UnknownBranch(string field) => Error.Validation(field, "unknown branch", "unknown_branch");
}
