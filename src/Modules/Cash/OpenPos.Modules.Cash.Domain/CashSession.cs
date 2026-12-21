// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>
/// A cash session (shift) of a register: OPEN, then CLOSING while the cashier counts, then CLOSED, which is immutable (CAJ-02 RN-6).
/// Everything that depends on the ledger (expected cash) is computed by the caller and passed in, so the state machine stays pure.
/// </summary>
public sealed class CashSession : AggregateRoot<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private CashSession()
    {
    }

    /// <summary>Gets the register.</summary>
    public Guid RegisterId { get; private set; }

    /// <summary>Gets the branch.</summary>
    public Guid BranchId { get; private set; }

        /// <summary>Gets the number, sequential per register.</summary>
    public long Number { get; private set; }

    /// <summary>Gets the status.</summary>
    public SessionStatus Status { get; private set; }

    /// <summary>Gets the user that opened the session.</summary>
    public Guid OpenedBy { get; private set; }

    /// <summary>
    /// Gets the cashier the session belongs to now: the opener until someone releases it, <c>null</c> while it is released, then whoever takes it.
    /// Only the holder (or a cashier of a shared session) sells in it; <see cref="OpenedBy"/> stays the opener for the Z report and the history.
    /// </summary>
    public Guid? HolderId { get; private set; }

    /// <summary>Gets whether the session is released: OPEN with no cashier, waiting for someone to take it.</summary>
    public bool IsReleased => Status == SessionStatus.Open && HolderId is null;

    /// <summary>Gets when the session was opened.</summary>
    public DateTimeOffset OpenedAt { get; private set; }

    /// <summary>Gets the float the session opened with.</summary>
    public decimal OpeningFloat { get; private set; }

    /// <summary>Gets the opening float by denomination.</summary>
    public CashBreakdown? OpeningBreakdown { get; private set; }

    /// <summary>Gets the float that was suggested when opening.</summary>
    public decimal? SuggestedFloat { get; private set; }

    /// <summary>Gets the note that explains a float that differs from the suggested one.</summary>
    public string? OpeningNote { get; private set; }

    /// <summary>Gets the snapshot of the register setting when the session was opened: other cashiers may sell in it.</summary>
    public bool AllowShared { get; private set; }

    /// <summary>Gets the snapshot: expected amounts stay hidden from cashiers until the session is closed.</summary>
    public bool BlindClose { get; private set; }

    /// <summary>Gets the snapshot of the closing tolerance.</summary>
    public decimal ClosingTolerance { get; private set; }

    /// <summary>Gets when the closing started.</summary>
    public DateTimeOffset? ClosingStartedAt { get; private set; }

    /// <summary>Gets the user that started the closing.</summary>
    public Guid? ClosingStartedBy { get; private set; }

    /// <summary>Gets when the count was declared.</summary>
    public DateTimeOffset? DeclaredAt { get; private set; }

    /// <summary>Gets the user that declared the count.</summary>
    public Guid? DeclaredBy { get; private set; }

    /// <summary>Gets the cash the cashier counted.</summary>
    public decimal? CountedCash { get; private set; }

    /// <summary>Gets the counted cash by denomination.</summary>
    public CashBreakdown? ClosingBreakdown { get; private set; }

    /// <summary>Gets the float left in the drawer for the next session.</summary>
    public decimal? FloatLeft { get; private set; }

    /// <summary>Gets what the cashier counted for each non-cash method.</summary>
    public IReadOnlyList<MethodCount> DeclaredMethodCounts { get; private set; } = [];

    /// <summary>Gets the user that closed the session.</summary>
    public Guid? ClosedBy { get; private set; }

    /// <summary>Gets when the session was closed.</summary>
    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>Gets the expected cash recorded at closing.</summary>
    public decimal? ExpectedCash { get; private set; }

    /// <summary>Gets the closing difference (counted minus expected).</summary>
    public decimal? CashDifference { get; private set; }

    /// <summary>Gets the difference the session closed with, kept the first time an offline document arrived after the closing (OFF-02 RN-9); null when none did.</summary>
    public decimal? DifferenceBeforeLateSync { get; private set; }

    /// <summary>Gets the CASH payment method the closing totals were written with; <c>null</c> for sessions closed before it was recorded.</summary>
    public Guid? ClosingCashMethodId { get; private set; }

    /// <summary>Gets the note that explains the closing difference.</summary>
    public string? ClosingNote { get; private set; }

    /// <summary>Gets the user that approved a difference beyond the tolerance.</summary>
    public Guid? ApprovedBy { get; private set; }

    /// <summary>Gets whether a count was declared.</summary>
    public bool IsDeclared => CountedCash is not null;

    /// <summary>Gets whether the session is OPEN: open (or closing) sessions accept ledger effects of their own, but only OPEN ones accept sales and movements.</summary>
    public bool IsOpen => Status == SessionStatus.Open;

    /// <summary>Opens a session.</summary>
    /// <param name="id">The requested id, or <c>null</c> to generate one.</param>
    /// <param name="registerId">The register.</param>
    /// <param name="branchId">The branch of the register.</param>
    /// <param name="number">The sequential number of the session in the register.</param>
    /// <param name="openedBy">The user that opens the session.</param>
    /// <param name="now">The current instant.</param>
    /// <param name="openingFloat">The float counted by the cashier.</param>
    /// <param name="breakdown">The float by denomination, or <c>null</c>.</param>
    /// <param name="suggestedFloat">The suggested float, or <c>null</c>.</param>
    /// <param name="note">The note that explains a float that differs from the suggested one.</param>
    /// <param name="settings">The settings of the register, snapshotted by the session.</param>
    /// <returns>The session, or a validation error.</returns>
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
            return CashSessionErrors.InvalidOpeningFloat();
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
            return CashSessionErrors.NoteTooLong();
        }

        if (suggestedFloat is { } suggested
            && Math.Abs(openingFloat - suggested) > settings.OpeningDifferenceThreshold
            && trimmedNote is null)
        {
            return CashSessionErrors.OpeningNoteRequired(openingFloat, suggested);
        }

        return new CashSession
        {
            Id = id ?? Guid.CreateVersion7(),
            RegisterId = registerId,
            BranchId = branchId,
            Number = number,
            Status = SessionStatus.Open,
            OpenedBy = openedBy,
            HolderId = openedBy,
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
    /// <param name="by">The user that starts the closing.</param>
    /// <param name="now">The current instant.</param>
    /// <returns>Success, or SESSION_NOT_OPEN.</returns>
    public Result StartClosing(Guid by, DateTimeOffset now)
    {
        if (Status != SessionStatus.Open)
        {
            return CashSessionErrors.NotOpen(Status);
        }

        Status = SessionStatus.Closing;
        ClosingStartedAt = now;
        ClosingStartedBy = by;
        return Result.Success();
    }

    /// <summary>Frees the OPEN session from its cashier without closing it, so another cashier of the register can take it with <see cref="Claim"/>.</summary>
    /// <returns>Success, SESSION_NOT_OPEN or SESSION_ALREADY_RELEASED.</returns>
    public Result Release()
    {
        if (Status != SessionStatus.Open)
        {
            return CashSessionErrors.NotOpen(Status);
        }

        if (HolderId is null)
        {
            return CashSessionErrors.AlreadyReleased();
        }

        HolderId = null;
        return Result.Success();
    }

    /// <summary>A cashier takes a released session and sells in it from now on.</summary>
    /// <param name="by">The user that takes the session.</param>
    /// <returns>Success, SESSION_NOT_OPEN or SESSION_NOT_RELEASED.</returns>
    public Result Claim(Guid by)
    {
        if (Status != SessionStatus.Open)
        {
            return CashSessionErrors.NotOpen(Status);
        }

        if (HolderId is not null)
        {
            return CashSessionErrors.NotReleased();
        }

        HolderId = by;
        return Result.Success();
    }

    /// <summary>CLOSING back to OPEN; the declaration is discarded.</summary>
    /// <returns>Success, or SESSION_NOT_CLOSING.</returns>
    public Result CancelClosing()
    {
        if (Status != SessionStatus.Closing)
        {
            return CashSessionErrors.NotClosing(Status);
        }

        Status = SessionStatus.Open;
        ClosingStartedAt = null;
        ClosingStartedBy = null;
        ClearDeclaration();
        return Result.Success();
    }

    /// <summary>Records the count (it can be redone while CLOSING) and returns the difference against <paramref name="expectedCash"/>.</summary>
    /// <param name="by">The user that declares the count.</param>
    /// <param name="now">The current instant.</param>
    /// <param name="countedCash">The cash counted.</param>
    /// <param name="breakdown">The counted cash by denomination, or <c>null</c>.</param>
    /// <param name="methodCounts">What was counted for each non-cash method.</param>
    /// <param name="floatLeft">The float left in the drawer.</param>
    /// <param name="expectedCash">The expected cash, computed from the ledger by the caller.</param>
    /// <returns>The difference, or a validation error.</returns>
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
            return CashSessionErrors.NotClosingStartFirst(Status);
        }

        if (countedCash < 0 || decimal.Round(countedCash, 4) != countedCash)
        {
            return CashSessionErrors.InvalidCountedCash();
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
            return CashSessionErrors.InvalidFloatLeft();
        }

        if (methodCounts.Any(count => count.Amount < 0))
        {
            return CashSessionErrors.NegativeMethodCount();
        }

        if (methodCounts.GroupBy(count => count.MethodId).Any(group => group.Count() > 1))
        {
            return CashSessionErrors.DuplicateMethodCount();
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
    /// <param name="expectedCash">The expected cash, computed from the ledger by the caller.</param>
    /// <returns>The difference, or NOT_DECLARED / SESSION_NOT_CLOSING.</returns>
    public Result<CashDifference> CurrentDifference(decimal expectedCash)
    {
        if (Status != SessionStatus.Closing)
        {
            return CashSessionErrors.NotClosing(Status);
        }

        if (CountedCash is not { } counted)
        {
            return CashSessionErrors.NotDeclared();
        }

        return new CashDifference(expectedCash, counted, CashDifferencePolicy.Difference(counted, expectedCash), ClosingTolerance);
    }

    /// <summary>
    /// CLOSING to CLOSED. Beyond the tolerance an approver (DIFFERENCE_APPROVAL_REQUIRED) and a note (REASON_REQUIRED) are needed.
    /// A closed session is immutable.
    /// </summary>
    /// <param name="by">The user that closes the session.</param>
    /// <param name="now">The current instant.</param>
    /// <param name="expectedCash">The expected cash, computed from the ledger by the caller.</param>
    /// <param name="note">The note that explains the difference.</param>
    /// <param name="approvedBy">The user that approves a difference beyond the tolerance, or <c>null</c>.</param>
    /// <param name="cashMethodId">The CASH method the closing totals are written with, or <c>null</c> when none is configured.</param>
    /// <returns>The difference, or the error that prevents the closing.</returns>
    public Result<CashDifference> Close(Guid by, DateTimeOffset now, decimal expectedCash, string? note, Guid? approvedBy, Guid? cashMethodId = null)
    {
        var difference = CurrentDifference(expectedCash);
        if (difference.IsFailure)
        {
            return difference;
        }

        var trimmedNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (trimmedNote is { Length: > 500 })
        {
            return CashSessionErrors.NoteTooLong();
        }

        if (difference.Value.OutOfTolerance)
        {
            if (approvedBy is null)
            {
                return CashSessionErrors.DifferenceApprovalRequired(difference.Value.Difference, ClosingTolerance);
            }

            if (trimmedNote is null)
            {
                return CashSessionErrors.DifferenceNoteRequired();
            }
        }

        Status = SessionStatus.Closed;
        ClosedBy = by;
        ClosedAt = now;
        ExpectedCash = expectedCash;
        CashDifference = difference.Value.Difference;
        ClosingNote = trimmedNote;
        ClosingCashMethodId = cashMethodId;
        ApprovedBy = difference.Value.OutOfTolerance ? approvedBy : null;
        return difference;
    }

    /// <summary>
    /// A document queued offline arrived after the closing (OFF-02 RN-9): the expected cash and the difference follow the ledger again. The first time, the
    /// difference of the closing is kept in <see cref="DifferenceBeforeLateSync"/>; the counted cash stays what the cashier counted.
    /// </summary>
    /// <param name="expectedCash">The expected cash computed from the ledger without the vault drop of the closing.</param>
    /// <returns>Success, or SESSION_NOT_CLOSED when the session is not CLOSED.</returns>
    public Result ApplyLateSync(decimal expectedCash)
    {
        if (Status != SessionStatus.Closed || CountedCash is not { } counted)
        {
            return CashSessionErrors.NotClosed(Status);
        }

        DifferenceBeforeLateSync ??= CashDifference;
        ExpectedCash = expectedCash;
        CashDifference = CashDifferencePolicy.Difference(counted, expectedCash);
        return Result.Success();
    }

    /// <summary>Open sessions only: the guard of the operations that need an OPEN session (movements).</summary>
    /// <returns>Success, or SESSION_NOT_OPEN.</returns>
    public Result EnsureOpen() =>
        Status == SessionStatus.Open
            ? Result.Success()
            : CashSessionErrors.NotOpen(Status);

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
