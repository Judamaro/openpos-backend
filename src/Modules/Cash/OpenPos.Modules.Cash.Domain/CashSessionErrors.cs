// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>Catalog of the expected errors of the cash session aggregate, its breakdowns and its ledger entries (the codes are those of Annex C of the spec).</summary>
public static class CashSessionErrors
{
    /// <summary>A denomination of a breakdown is zero, negative or has too many decimals.</summary>
    /// <returns>VALIDATION_FAILED on <c>breakdown</c>.</returns>
    public static Error InvalidDenomination() => Error.Validation("breakdown", "denominations must be greater than zero", "invalid_denomination");

    /// <summary>A count of a breakdown is negative.</summary>
    /// <returns>VALIDATION_FAILED on <c>breakdown</c>.</returns>
    public static Error InvalidQuantity() => Error.Validation("breakdown", "counts must not be negative", "invalid_quantity");

    /// <summary>The declared total does not equal the sum of the breakdown.</summary>
    /// <param name="breakdownTotal">The sum of the breakdown.</param>
    /// <param name="declaredTotal">The declared total.</param>
    /// <returns>BREAKDOWN_MISMATCH.</returns>
    public static Error BreakdownMismatch(decimal breakdownTotal, decimal declaredTotal) =>
        Error.From(ErrorCodes.BreakdownMismatch, detail: $"The breakdown adds up to {breakdownTotal:0.####} but {declaredTotal:0.####} was declared");

    /// <summary>A sale payment has a non-positive amount or a negative change.</summary>
    /// <returns>VALIDATION_FAILED on <c>payments</c>.</returns>
    public static Error InvalidPaymentAmount() =>
        Error.Validation("payments", "amounts must be greater than zero and the change must not be negative", "invalid_amount");

    /// <summary>The cash handed over does not cover the change.</summary>
    /// <returns>TENDERED_LESS_THAN_AMOUNT.</returns>
    public static Error TenderedLessThanAmount() => Error.From(ErrorCodes.TenderedLessThanAmount, detail: "the cash handed over does not cover the change");

    /// <summary>A refund has a non-positive amount.</summary>
    /// <returns>VALIDATION_FAILED on <c>refunds</c>.</returns>
    public static Error InvalidRefundAmount() => Error.Validation("refunds", "amounts must be greater than zero", "invalid_amount");

    /// <summary>The opening float is negative or has too many decimals.</summary>
    /// <returns>VALIDATION_FAILED on <c>opening_float</c>.</returns>
    public static Error InvalidOpeningFloat() => Error.Validation("opening_float", "must not be negative", "invalid_amount");

    /// <summary>A note exceeds 500 characters.</summary>
    /// <returns>VALIDATION_FAILED on <c>note</c>.</returns>
    public static Error NoteTooLong() => Error.Validation("note", "must not exceed 500 characters", "too_long");

    /// <summary>The float differs from the suggested one by more than the threshold and no note explains it (CAJ-01 RN-4).</summary>
    /// <param name="openingFloat">The float counted by the cashier.</param>
    /// <param name="suggestedFloat">The suggested float.</param>
    /// <returns>OPENING_NOTE_REQUIRED.</returns>
    public static Error OpeningNoteRequired(decimal openingFloat, decimal suggestedFloat) =>
        Error.From(
            ErrorCodes.OpeningNoteRequired,
            detail: $"The float {openingFloat:0.####} differs from the suggested {suggestedFloat:0.####}: explain it in the note");

    /// <summary>The session is not OPEN.</summary>
    /// <param name="status">The current status.</param>
    /// <returns>SESSION_NOT_OPEN.</returns>
    public static Error NotOpen(SessionStatus status) => Error.From(ErrorCodes.SessionNotOpen, detail: $"The session is {status.ToString().ToUpperInvariant()}");

    /// <summary>The session has no cashier already.</summary>
    /// <returns>SESSION_ALREADY_RELEASED.</returns>
    public static Error AlreadyReleased() => Error.From(ErrorCodes.SessionAlreadyReleased, detail: "The session is already released");

    /// <summary>The session still has a cashier, so it cannot be taken.</summary>
    /// <returns>SESSION_NOT_RELEASED.</returns>
    public static Error NotReleased() => Error.From(ErrorCodes.SessionNotReleased, detail: "The session has a cashier: release it first");

    /// <summary>The session is not CLOSED.</summary>
    /// <param name="status">The current status.</param>
    /// <returns>INVALID_STATE.</returns>
    public static Error NotClosed(SessionStatus status) => Error.From(ErrorCodes.InvalidState, detail: $"The session is {status.ToString().ToUpperInvariant()}, not CLOSED");

    /// <summary>The session is not CLOSING.</summary>
    /// <param name="status">The current status.</param>
    /// <returns>SESSION_NOT_CLOSING.</returns>
    public static Error NotClosing(SessionStatus status) => Error.From(ErrorCodes.SessionNotClosing, detail: $"The session is {status.ToString().ToUpperInvariant()}");

    /// <summary>A count cannot be declared because the closing was not started.</summary>
    /// <param name="status">The current status.</param>
    /// <returns>SESSION_NOT_CLOSING.</returns>
    public static Error NotClosingStartFirst(SessionStatus status) =>
        Error.From(ErrorCodes.SessionNotClosing, detail: $"The session is {status.ToString().ToUpperInvariant()}: start the closing first");

    /// <summary>The counted cash is negative or has too many decimals.</summary>
    /// <returns>VALIDATION_FAILED on <c>counted_cash</c>.</returns>
    public static Error InvalidCountedCash() => Error.Validation("counted_cash", "must not be negative", "invalid_amount");

    /// <summary>The float left is negative or exceeds the counted cash.</summary>
    /// <returns>VALIDATION_FAILED on <c>float_left</c>.</returns>
    public static Error InvalidFloatLeft() => Error.Validation("float_left", "must be between zero and the counted cash", "invalid_amount");

    /// <summary>A counted amount of a payment method is negative.</summary>
    /// <returns>VALIDATION_FAILED on <c>method_counts</c>.</returns>
    public static Error NegativeMethodCount() => Error.Validation("method_counts", "amounts must not be negative", "invalid_amount");

    /// <summary>A payment method appears twice in the declared counts.</summary>
    /// <returns>VALIDATION_FAILED on <c>method_counts</c>.</returns>
    public static Error DuplicateMethodCount() => Error.Validation("method_counts", "a method can only appear once", "duplicate");

    /// <summary>The count was not declared before closing.</summary>
    /// <returns>NOT_DECLARED.</returns>
    public static Error NotDeclared() => Error.From(ErrorCodes.NotDeclared, detail: "Declare the count before closing");

    /// <summary>The difference is beyond the tolerance and nobody approved it (CAJ-02 RN-4).</summary>
    /// <param name="difference">The difference.</param>
    /// <param name="tolerance">The closing tolerance.</param>
    /// <returns>DIFFERENCE_APPROVAL_REQUIRED.</returns>
    public static Error DifferenceApprovalRequired(decimal difference, decimal tolerance) =>
        Error.From(ErrorCodes.DifferenceApprovalRequired, detail: $"The difference of {difference:0.####} is beyond the tolerance of {tolerance:0.####}");

    /// <summary>The difference is beyond the tolerance and no note explains it (CAJ-02 RN-4).</summary>
    /// <returns>REASON_REQUIRED.</returns>
    public static Error DifferenceNoteRequired() => Error.From(ErrorCodes.ReasonRequired, detail: "The difference is beyond the tolerance: explain it in the note");

    /// <summary>The cash session does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound() => Error.NotFound("Cash session not found");

    /// <summary>The register has no open cash session.</summary>
    /// <param name="suggestedFloat">The float suggested for the next opening, or <c>null</c>.</param>
    /// <returns>NOT_FOUND with the extension <c>suggested_float</c>.</returns>
    public static Error NoOpenSession(decimal? suggestedFloat) =>
        Error.NotFound("The register has no open cash session")
            .WithExtension("suggested_float", suggestedFloat?.ToString("F4", System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>There is no authenticated user.</summary>
    /// <returns>UNAUTHENTICATED.</returns>
    public static Error Unauthenticated() => Error.From(ErrorCodes.Unauthenticated);

    /// <summary>The register, or its branch, is not active.</summary>
    /// <returns>REGISTER_INACTIVE.</returns>
    public static Error RegisterInactive() => Error.From(ErrorCodes.RegisterInactive, detail: "The register (or its branch) is not active");

    /// <summary>A terminal tried to open the session of another register.</summary>
    /// <returns>FORBIDDEN.</returns>
    public static Error TerminalRegisterMismatch() => Error.From(ErrorCodes.Forbidden, detail: "A terminal can only open the cash session of its own register");

    /// <summary>Neither the opening float nor its breakdown was sent.</summary>
    /// <returns>VALIDATION_FAILED on <c>opening_float</c>.</returns>
    public static Error OpeningFloatRequired() => Error.Validation("opening_float", "send opening_float or opening_breakdown", "required");

    /// <summary>The register already has an OPEN or CLOSING session.</summary>
    /// <param name="existingId">The existing session.</param>
    /// <param name="number">The number of the existing session.</param>
    /// <param name="status">The status of the existing session.</param>
    /// <returns>SESSION_ALREADY_OPEN with the extension <c>existing_id</c>.</returns>
    public static Error AlreadyOpen(Guid existingId, long number, SessionStatus status) =>
        Error.From(ErrorCodes.SessionAlreadyOpen, detail: $"The register already has the session {number} {status.ToString().ToUpperInvariant()}")
            .WithExtension("existing_id", existingId);

    /// <summary>A unique index rejected a concurrent opening of the same register.</summary>
    /// <returns>SESSION_ALREADY_OPEN.</returns>
    public static Error AlreadyOpenOnWrite() => Error.From(ErrorCodes.SessionAlreadyOpen, detail: "The register already has an open cash session");

    /// <summary>The requested session id is already taken.</summary>
    /// <returns>VALIDATION_FAILED on <c>id</c>.</returns>
    public static Error IdTaken() => Error.Validation("id", "is already in use", "id_taken");

    /// <summary>Neither the counted cash nor its breakdown was sent.</summary>
    /// <returns>VALIDATION_FAILED on <c>counted_cash</c>.</returns>
    public static Error CountRequired() => Error.Validation("counted_cash", "send counted_cash or breakdown", "required");

    /// <summary>A declared method count refers to an unknown payment method.</summary>
    /// <param name="index">The position of the count in <c>method_counts</c>.</param>
    /// <returns>VALIDATION_FAILED on <c>method_counts[index].method_id</c>.</returns>
    public static Error UnknownPaymentMethod(int index) => Error.Validation($"method_counts[{index}].method_id", "unknown payment method", "unknown_method");

    /// <summary>A declared method count refers to the CASH method, which is declared in <c>counted_cash</c>.</summary>
    /// <param name="index">The position of the count in <c>method_counts</c>.</param>
    /// <returns>VALIDATION_FAILED on <c>method_counts[index].method_id</c>.</returns>
    public static Error CashMethodDeclaredInCount(int index) =>
        Error.Validation($"method_counts[{index}].method_id", "the cash is declared in counted_cash", "cash_method");

    /// <summary>Sales are still DRAFT or PARKED (CAJ-02 RN-3).</summary>
    /// <param name="saleIds">The open sales.</param>
    /// <returns>OPEN_SALES_PENDING with the extension <c>sale_ids</c>.</returns>
    public static Error OpenSalesPending(IReadOnlyList<Guid> saleIds) =>
        Error.From(ErrorCodes.OpenSalesPending, detail: $"{saleIds.Count} sale(s) are still open (DRAFT or PARKED)")
            .WithExtension("sale_ids", saleIds);

    /// <summary>Payments are still PENDING (CAJ-02 RN-3).</summary>
    /// <param name="pendingPayments">The number of pending payments.</param>
    /// <returns>PENDING_PAYMENTS with the extension <c>pending_payments</c>.</returns>
    public static Error PendingPayments(int pendingPayments) =>
        Error.From(ErrorCodes.PendingPayments, detail: $"{pendingPayments} payment(s) are still PENDING")
            .WithExtension("pending_payments", pendingPayments);

    /// <summary>The difference is beyond the tolerance and the user cannot approve it.</summary>
    /// <param name="difference">The difference.</param>
    /// <param name="tolerance">The closing tolerance.</param>
    /// <returns>DIFFERENCE_APPROVAL_REQUIRED with the extension <c>tolerance</c>.</returns>
    public static Error DifferenceNeedsSupervisor(decimal difference, decimal tolerance) =>
        Error.From(
                ErrorCodes.DifferenceApprovalRequired,
                detail: $"The difference of {difference:0.####} is beyond the tolerance of {tolerance:0.####}: a supervisor must authorize it")
            .WithExtension("tolerance", tolerance.ToString("F4", System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>Only the cashier of the session or a supervisor can see it.</summary>
    /// <returns>FORBIDDEN.</returns>
    public static Error ViewForbidden() => Error.From(ErrorCodes.Forbidden, detail: "Only the cashier of the session or a supervisor can see it");

    /// <summary>Only the cashier of the session (or of a shared session) or a supervisor can operate it.</summary>
    /// <returns>FORBIDDEN.</returns>
    public static Error OperateForbidden() =>
        Error.From(ErrorCodes.Forbidden, detail: "Only the cashier of the session (or a cashier of a shared session) or a supervisor can operate it");

    /// <summary>The session does not exist, so there is none to sell in.</summary>
    /// <returns>NO_OPEN_CASH_SESSION.</returns>
    public static Error NoOpenCashSession() => Error.From(ErrorCodes.NoOpenCashSession, detail: "The cash session does not exist");

    /// <summary>The session is CLOSING or CLOSED and no longer accepts sales.</summary>
    /// <param name="status">The current status, upper case.</param>
    /// <returns>CASH_SESSION_CLOSED.</returns>
    public static Error ClosedForSales(string status) => Error.From(ErrorCodes.CashSessionClosed, detail: $"The cash session is {status}");

    /// <summary>The cashier needs the permission to use a shared session.</summary>
    /// <returns>FORBIDDEN.</returns>
    public static Error SharedSessionForbidden() => Error.From(ErrorCodes.Forbidden, detail: PermissionCodes.CashSessionUseShared);
}
