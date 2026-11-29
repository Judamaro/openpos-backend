// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>Catalog of the expected errors of cash movements (the codes are those of Annex C of the spec).</summary>
public static class CashMovementErrors
{
    /// <summary>The amount is not positive or has more than 4 decimals.</summary>
    /// <returns>VALIDATION_FAILED on <c>amount</c>.</returns>
    public static Error InvalidAmount() => Error.Validation("amount", "must be greater than zero with at most 4 decimals", "invalid_amount");

    /// <summary>The reason is not active.</summary>
    /// <param name="reasonCode">The code of the reason.</param>
    /// <returns>VALIDATION_FAILED on <c>reason_code</c>.</returns>
    public static Error UnknownReason(string reasonCode) => Error.Validation("reason_code", $"the reason '{reasonCode}' is not active", "unknown_reason");

    /// <summary>The reason does not allow the direction of the movement.</summary>
    /// <param name="reasonName">The name of the reason.</param>
    /// <returns>VALIDATION_FAILED on <c>reason_code</c>.</returns>
    public static Error ReasonDirectionMismatch(string reasonName) =>
        Error.Validation("reason_code", $"the reason '{reasonName}' does not allow this direction", "reason_direction_mismatch");

    /// <summary>The note exceeds 500 characters.</summary>
    /// <returns>VALIDATION_FAILED on <c>note</c>.</returns>
    public static Error NoteTooLong() => Error.Validation("note", "must not exceed 500 characters", "too_long");

    /// <summary>The reason needs a note and none was given.</summary>
    /// <param name="reasonName">The name of the reason.</param>
    /// <returns>REASON_REQUIRED.</returns>
    public static Error ReasonNoteRequired(string reasonName) => Error.From(ErrorCodes.ReasonRequired, detail: $"The reason '{reasonName}' needs a note");

    /// <summary>The reference type and the reference id must be sent together.</summary>
    /// <returns>VALIDATION_FAILED on <c>reference_id</c>.</returns>
    public static Error ReferenceIncomplete() => Error.Validation("reference_id", "reference_type and reference_id go together", "invalid");

    /// <summary>The reference type exceeds 40 characters.</summary>
    /// <returns>VALIDATION_FAILED on <c>reference_type</c>.</returns>
    public static Error ReferenceTypeTooLong() => Error.Validation("reference_type", "must not exceed 40 characters", "too_long");

    /// <summary>The movement does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound() => Error.NotFound("Cash movement not found");

    /// <summary>The reason code was not sent.</summary>
    /// <returns>REASON_REQUIRED.</returns>
    public static Error ReasonCodeRequired() => Error.From(ErrorCodes.ReasonRequired, detail: "reason_code is required");

    /// <summary>The reason code is not in the catalog.</summary>
    /// <param name="reasonCode">The unknown code.</param>
    /// <returns>VALIDATION_FAILED on <c>reason_code</c>.</returns>
    public static Error UnknownReasonCode(string reasonCode) => Error.Validation("reason_code", $"unknown reason '{reasonCode}'", "unknown_reason");

    /// <summary>The requested movement id is already taken.</summary>
    /// <returns>VALIDATION_FAILED on <c>id</c>.</returns>
    public static Error IdTaken() => Error.Validation("id", "is already in use", "id_taken");

    /// <summary>A reversal cannot be reversed.</summary>
    /// <returns>INVALID_STATE.</returns>
    public static Error ReversalNotReversible() => Error.From(ErrorCodes.InvalidState, detail: "A reversal cannot be reversed");

    /// <summary>The automatic vault drop of a closing cannot be reversed.</summary>
    /// <returns>INVALID_STATE.</returns>
    public static Error AutomaticNotReversible() => Error.From(ErrorCodes.InvalidState, detail: "The automatic vault drop of a closing cannot be reversed");

    /// <summary>The movement was already reversed.</summary>
    /// <returns>INVALID_STATE.</returns>
    public static Error AlreadyReversed() => Error.From(ErrorCodes.InvalidState, detail: "The movement was already reversed");

    /// <summary>The withdrawal is larger than the cash in the drawer.</summary>
    /// <returns>INSUFFICIENT_CASH.</returns>
    public static Error InsufficientCash() => Error.From(ErrorCodes.InsufficientCash, detail: "The withdrawal is larger than the cash in the drawer");

    /// <summary>The withdrawal is above the threshold and needs the approval of a supervisor (CAJ-04 RN-3).</summary>
    /// <param name="threshold">The approval threshold.</param>
    /// <returns>CASH_MOVEMENT_APPROVAL_REQUIRED.</returns>
    public static Error ApprovalRequired(decimal? threshold) =>
        Error.From(ErrorCodes.CashMovementApprovalRequired, detail: $"Withdrawals above {threshold:0.####} need the approval of a supervisor");
}
