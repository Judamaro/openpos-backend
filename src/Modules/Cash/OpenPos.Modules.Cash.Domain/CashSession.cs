// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Cash.Domain;

public enum SessionStatus
{
    Open,
    Closing,
    Closed,
}

/// <summary>What the cashier counted for a non-cash payment method (the total of the vouchers).</summary>
public sealed record MethodCount(Guid MethodId, decimal Amount);

/// <summary>Outcome of comparing a count with the expected cash.</summary>
public sealed record CashDifference(decimal ExpectedCash, decimal CountedCash, decimal Difference, decimal Tolerance)
{
    public bool OutOfTolerance => CashDifferencePolicy.IsOutOfTolerance(Difference, Tolerance);
}

/// <summary>Method total written when the session closes (<c>cash_session_method_totals</c>).</summary>
public sealed class CashSessionMethodTotal
{
    private CashSessionMethodTotal()
    {
    }

    public Guid SessionId { get; private set; }

    public Guid PaymentMethodId { get; private set; }

    public decimal ExpectedAmount { get; private set; }

    public decimal CountedAmount { get; private set; }

    public decimal Difference { get; private set; }

    public static CashSessionMethodTotal Create(Guid sessionId, Guid methodId, decimal expected, decimal counted) =>
        new() { SessionId = sessionId, PaymentMethodId = methodId, ExpectedAmount = expected, CountedAmount = counted, Difference = counted - expected };
}

/// <summary>
/// A cash session (shift) of a register: OPEN, then CLOSING while the cashier counts, then CLOSED, which is immutable (CAJ-02 RN-6).
/// Everything that depends on the ledger (expected cash) is computed by the caller and passed in, so the state machine stays pure.
/// </summary>
public sealed class CashSession : AggregateRoot<Guid>
{
    private CashSession()
    {
    }

    public Guid RegisterId { get; private set; }

    public Guid BranchId { get; private set; }

    /// <summary>Sequential per register.</summary>
    public long Number { get; private set; }

    public SessionStatus Status { get; private set; }

    public Guid OpenedBy { get; private set; }

    public DateTimeOffset OpenedAt { get; private set; }

    public decimal OpeningFloat { get; private set; }

    public CashBreakdown? OpeningBreakdown { get; private set; }

    public decimal? SuggestedFloat { get; private set; }

    public string? OpeningNote { get; private set; }

    /// <summary>Snapshot of the register setting when the session was opened: other cashiers may sell in it.</summary>
    public bool AllowShared { get; private set; }

    /// <summary>Snapshot: expected amounts stay hidden from cashiers until the session is closed.</summary>
    public bool BlindClose { get; private set; }

    /// <summary>Snapshot of the closing tolerance.</summary>
    public decimal ClosingTolerance { get; private set; }

    public DateTimeOffset? ClosingStartedAt { get; private set; }

    public Guid? ClosingStartedBy { get; private set; }

    public DateTimeOffset? DeclaredAt { get; private set; }

    public Guid? DeclaredBy { get; private set; }

    public decimal? CountedCash { get; private set; }

    public CashBreakdown? ClosingBreakdown { get; private set; }

    public decimal? FloatLeft { get; private set; }

    public IReadOnlyList<MethodCount> DeclaredMethodCounts { get; private set; } = [];

    public Guid? ClosedBy { get; private set; }

    public DateTimeOffset? ClosedAt { get; private set; }

    public decimal? ExpectedCash { get; private set; }

    public decimal? CashDifference { get; private set; }

    public string? ClosingNote { get; private set; }

    public Guid? ApprovedBy { get; private set; }

    public bool IsDeclared => CountedCash is not null;

    /// <summary>Open (or closing) sessions accept ledger effects of their own; only OPEN ones accept sales and movements.</summary>
    public bool IsOpen => Status == SessionStatus.Open;

    public static Result<CashSession> Open(
        Guid? id,
        Guid registerId,
        Guid branchId,
        long number,
        Guid openedBy,
        DateTimeOffset now,
        decimal openingFloat,
        CashBreakdown? breakdown,
        decimal? suggestedFloat,
        string? note,
        RegisterCashSettings settings)
    {
        if (openingFloat < 0 || decimal.Round(openingFloat, 4) != openingFloat)
        {
            return Error.Validation("opening_float", "must not be negative", "invalid_amount");
        }

        if (breakdown is not null)
        {
            var matches = breakdown.VerifyTotal(openingFloat);
            if (matches.IsFailure)
            {
                return matches.Error;
            }
        }

        var trimmedNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (trimmedNote is { Length: > 500 })
        {
            return Error.Validation("note", "must not exceed 500 characters", "too_long");
        }

        if (suggestedFloat is { } suggested
            && Math.Abs(openingFloat - suggested) > settings.OpeningDifferenceThreshold
            && trimmedNote is null)
        {
            return Error.From(
                ErrorCodes.OpeningNoteRequired,
                detail: $"The float {openingFloat:0.####} differs from the suggested {suggested:0.####}: explain it in the note");
        }

        return new CashSession
        {
            Id = id ?? Guid.CreateVersion7(),
            RegisterId = registerId,
            BranchId = branchId,
            Number = number,
            Status = SessionStatus.Open,
            OpenedBy = openedBy,
            OpenedAt = now,
            OpeningFloat = openingFloat,
            OpeningBreakdown = breakdown,
            SuggestedFloat = suggestedFloat,
            OpeningNote = trimmedNote,
            AllowShared = settings.AllowSharedSession,
            BlindClose = settings.BlindClose,
            ClosingTolerance = settings.ClosingTolerance,
        };
    }

    /// <summary>OPEN to CLOSING: from now on <c>ICashSessionGateway</c> rejects new sales.</summary>
    public Result StartClosing(Guid by, DateTimeOffset now)
    {
        if (Status != SessionStatus.Open)
        {
            return Error.From(ErrorCodes.SessionNotOpen, detail: $"The session is {Status.ToString().ToUpperInvariant()}");
        }

        Status = SessionStatus.Closing;
        ClosingStartedAt = now;
        ClosingStartedBy = by;
        return Result.Success();
    }

    /// <summary>CLOSING back to OPEN; the declaration is discarded.</summary>
    public Result CancelClosing()
    {
        if (Status != SessionStatus.Closing)
        {
            return Error.From(ErrorCodes.SessionNotClosing, detail: $"The session is {Status.ToString().ToUpperInvariant()}");
        }

        Status = SessionStatus.Open;
        ClosingStartedAt = null;
        ClosingStartedBy = null;
        ClearDeclaration();
        return Result.Success();
    }

    /// <summary>Records the count (it can be redone while CLOSING) and returns the difference against <paramref name="expectedCash"/>.</summary>
    public Result<CashDifference> Declare(
        Guid by,
        DateTimeOffset now,
        decimal countedCash,
        CashBreakdown? breakdown,
        IReadOnlyList<MethodCount> methodCounts,
        decimal floatLeft,
        decimal expectedCash)
    {
        if (Status != SessionStatus.Closing)
        {
            return Error.From(ErrorCodes.SessionNotClosing, detail: $"The session is {Status.ToString().ToUpperInvariant()}: start the closing first");
        }

        if (countedCash < 0 || decimal.Round(countedCash, 4) != countedCash)
        {
            return Error.Validation("counted_cash", "must not be negative", "invalid_amount");
        }

        if (breakdown is not null)
        {
            var matches = breakdown.VerifyTotal(countedCash);
            if (matches.IsFailure)
            {
                return matches.Error;
            }
        }

        if (floatLeft < 0 || floatLeft > countedCash)
        {
            return Error.Validation("float_left", "must be between zero and the counted cash", "invalid_amount");
        }

        if (methodCounts.Any(m => m.Amount < 0))
        {
            return Error.Validation("method_counts", "amounts must not be negative", "invalid_amount");
        }

        if (methodCounts.GroupBy(m => m.MethodId).Any(g => g.Count() > 1))
        {
            return Error.Validation("method_counts", "a method can only appear once", "duplicate");
        }

        CountedCash = countedCash;
        ClosingBreakdown = breakdown;
        FloatLeft = floatLeft;
        DeclaredMethodCounts = [.. methodCounts];
        DeclaredAt = now;
        DeclaredBy = by;
        return new CashDifference(expectedCash, countedCash, CashDifferencePolicy.Difference(countedCash, expectedCash), ClosingTolerance);
    }

    /// <summary>
    /// The difference the session would close with, from the declared count and the current expected cash; fails with NOT_DECLARED when
    /// nothing was declared and SESSION_NOT_CLOSING outside CLOSING.
    /// </summary>
    public Result<CashDifference> CurrentDifference(decimal expectedCash)
    {
        if (Status != SessionStatus.Closing)
        {
            return Error.From(ErrorCodes.SessionNotClosing, detail: $"The session is {Status.ToString().ToUpperInvariant()}");
        }

        if (CountedCash is not { } counted)
        {
            return Error.From(ErrorCodes.NotDeclared, detail: "Declare the count before closing");
        }

        return new CashDifference(expectedCash, counted, CashDifferencePolicy.Difference(counted, expectedCash), ClosingTolerance);
    }

    /// <summary>
    /// CLOSING to CLOSED. Beyond the tolerance an approver (DIFFERENCE_APPROVAL_REQUIRED) and a note (REASON_REQUIRED) are needed.
    /// A closed session is immutable.
    /// </summary>
    public Result<CashDifference> Close(Guid by, DateTimeOffset now, decimal expectedCash, string? note, Guid? approvedBy)
    {
        var difference = CurrentDifference(expectedCash);
        if (difference.IsFailure)
        {
            return difference;
        }

        var trimmedNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (trimmedNote is { Length: > 500 })
        {
            return Error.Validation("note", "must not exceed 500 characters", "too_long");
        }

        if (difference.Value.OutOfTolerance)
        {
            if (approvedBy is null)
            {
                return Error.From(ErrorCodes.DifferenceApprovalRequired, detail: $"The difference of {difference.Value.Difference:0.####} is beyond the tolerance of {ClosingTolerance:0.####}");
            }

            if (trimmedNote is null)
            {
                return Error.From(ErrorCodes.ReasonRequired, detail: "The difference is beyond the tolerance: explain it in the note");
            }
        }

        Status = SessionStatus.Closed;
        ClosedBy = by;
        ClosedAt = now;
        ExpectedCash = expectedCash;
        CashDifference = difference.Value.Difference;
        ClosingNote = trimmedNote;
        ApprovedBy = difference.Value.OutOfTolerance ? approvedBy : null;
        return difference;
    }

    /// <summary>Open sessions only: the guard of the operations that need an OPEN session (movements).</summary>
    public Result EnsureOpen() =>
        Status == SessionStatus.Open
            ? Result.Success()
            : Error.From(ErrorCodes.SessionNotOpen, detail: $"The session is {Status.ToString().ToUpperInvariant()}");

    private void ClearDeclaration()
    {
        CountedCash = null;
        ClosingBreakdown = null;
        FloatLeft = null;
        DeclaredMethodCounts = [];
        DeclaredAt = null;
        DeclaredBy = null;
    }
}
