// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>Catalog of the expected errors of the stock adjustment aggregate and its reasons (the codes are those of Annex C of the spec).</summary>
public static class StockAdjustmentErrors
{
    /// <summary>The reason requires a note and it is missing or too short.</summary>
    /// <param name="reasonName">Display name of the reason.</param>
    /// <param name="minLength">Minimum length of the note.</param>
    /// <returns>REASON_REQUIRED.</returns>
    public static Error ReasonNoteRequired(string reasonName, int minLength) =>
        Error.From(ErrorCodes.ReasonRequired, detail: $"The reason '{reasonName}' needs a note of at least {minLength} characters");

    /// <summary>The request has no reason code.</summary>
    /// <returns>REASON_REQUIRED.</returns>
    public static Error ReasonCodeRequired() => Error.From(ErrorCodes.ReasonRequired, detail: "reason_code is required");

    /// <summary>The reason does not exist or is inactive.</summary>
    /// <param name="reasonCode">The code as the client sent it.</param>
    /// <returns>VALIDATION_FAILED on <c>reason_code</c>.</returns>
    public static Error UnknownReason(string reasonCode) =>
        Error.Validation("reason_code", $"unknown or inactive reason '{reasonCode}'", "unknown_reason");

    /// <summary>The adjustment does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound() => Error.NotFound("Adjustment not found");

    /// <summary>The client-chosen identifier is already used by another adjustment.</summary>
    /// <returns>VALIDATION_FAILED on <c>id</c>.</returns>
    public static Error IdTaken() => Error.Validation("id", "is already in use", "id_taken");

    /// <summary>An adjustment needs at least one line.</summary>
    /// <returns>VALIDATION_FAILED on <c>lines</c>.</returns>
    public static Error LinesRequired() => Error.Validation("lines", "an adjustment needs at least one line", "required");

    /// <summary>A line has a zero quantity or more than three decimals.</summary>
    /// <param name="index">Zero-based index of the line.</param>
    /// <returns>VALIDATION_FAILED on <c>lines[index].quantity_delta</c>.</returns>
    public static Error InvalidLineQuantity(int index) =>
        Error.Validation($"lines[{index}].quantity_delta", "must be non-zero with at most 3 decimals", ErrorCodes.InvalidQuantity);

    /// <summary>A line has a negative unit cost.</summary>
    /// <param name="index">Zero-based index of the line.</param>
    /// <returns>VALIDATION_FAILED on <c>lines[index].unit_cost</c>.</returns>
    public static Error NegativeLineCost(int index) => Error.Validation($"lines[{index}].unit_cost", "must not be negative");

    /// <summary>The sign of a line is not allowed by the reason (an IN reason with a negative delta, or the opposite).</summary>
    /// <param name="index">Zero-based index of the line.</param>
    /// <param name="reasonName">Display name of the reason.</param>
    /// <returns>VALIDATION_FAILED on <c>lines[index].quantity_delta</c>.</returns>
    public static Error ReasonDirectionMismatch(int index, string reasonName) =>
        Error.Validation($"lines[{index}].quantity_delta", $"the reason '{reasonName}' does not allow this direction", "reason_direction_mismatch");

    /// <summary>The adjustment cannot be reversed: it is not POSTED, or it is itself a reversal.</summary>
    /// <param name="status">The current status of the adjustment.</param>
    /// <param name="isReversal">Whether the adjustment reverts another one.</param>
    /// <returns>INVALID_STATE.</returns>
    public static Error NotReversible(AdjustmentStatus status, bool isReversal) =>
        Error.From(ErrorCodes.InvalidState, detail: isReversal
            ? "a reversal cannot be reversed"
            : $"only a POSTED adjustment can be reversed (it is {status.ToString().ToUpperInvariant()})");

    /// <summary>The adjustment is not a DRAFT any more.</summary>
    /// <param name="status">The current status.</param>
    /// <returns>INVALID_STATE.</returns>
    public static Error NotDraft(AdjustmentStatus status) =>
        Error.From(ErrorCodes.InvalidState, detail: $"the adjustment is {status.ToString().ToUpperInvariant()}, not DRAFT");

    /// <summary>The adjustment is not POSTED, so it cannot be marked as reversed.</summary>
    /// <param name="status">The current status.</param>
    /// <returns>INVALID_STATE.</returns>
    public static Error NotPosted(AdjustmentStatus status) =>
        Error.From(ErrorCodes.InvalidState, detail: $"the adjustment is {status.ToString().ToUpperInvariant()}, not POSTED");

    /// <summary>Two reversals of the same adjustment raced and the unique index rejected the second.</summary>
    /// <returns>INVALID_STATE.</returns>
    public static Error AlreadyReversed() => Error.From(ErrorCodes.InvalidState, detail: "The adjustment was already reversed");

    /// <summary>The adjustment is worth more than the approval threshold and the caller cannot approve it.</summary>
    /// <param name="total">Value of the adjustment.</param>
    /// <param name="threshold">Approval threshold in force.</param>
    /// <returns>ADJUSTMENT_APPROVAL_REQUIRED with the <c>value</c> and <c>threshold</c> extensions.</returns>
    public static Error ApprovalRequired(decimal total, decimal threshold) =>
        Error.From(ErrorCodes.AdjustmentApprovalRequired, detail: $"The adjustment is worth {total:0.####}, above the approval threshold of {threshold:0.####}")
            .WithExtension("value", total.ToString("F4", System.Globalization.CultureInfo.InvariantCulture))
            .WithExtension("threshold", threshold.ToString("F4", System.Globalization.CultureInfo.InvariantCulture));
}
