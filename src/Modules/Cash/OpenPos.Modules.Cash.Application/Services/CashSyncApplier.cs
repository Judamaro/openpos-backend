// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Application.Services;

/// <summary>
/// <see cref="ICashSyncApplier"/>: the cash side of the operations a terminal queued offline. Documents go to the ledger of their session whatever its
/// state; a CLOSED session recomputes its expected cash and difference from the ledger, once per late document, and keeps the difference it closed with.
/// </summary>
/// <param name="sessions">The cash sessions.</param>
/// <param name="ledger">The cash ledger.</param>
/// <param name="movements">The cash movements and their reasons.</param>
/// <param name="methods">The payment methods.</param>
/// <param name="unitOfWork">The unit of work of the module.</param>
/// <param name="audit">The audit log.</param>
/// <param name="events">The integration event bus.</param>
internal sealed class CashSyncApplier(
    ICashSessionRepository sessions,
    ICashLedgerStore ledger,
    IMovementRepository movements,
    IPaymentMethodRepository methods,
    ICashUnitOfWork unitOfWork,
    IAuditLog audit,
    IEventBus events) : ICashSyncApplier
{
    private const string SaleDocument = "SALE";
    private const string MovementDocument = "CASH_MOVEMENT";

    /// <inheritdoc />
    public async Task<Result<CashSessionInfo>> ResolveSessionAsync(Guid sessionId, Guid registerId, CancellationToken cancellationToken = default)
    {
        var session = await sessions.LockForSyncAsync(sessionId, cancellationToken);
        if (session is null)
        {
            return Error.From(ErrorCodes.CashSessionInvalid, detail: "The cash session does not exist");
        }

        if (session.RegisterId != registerId)
        {
            return Error.From(ErrorCodes.CashSessionInvalid, detail: "The cash session belongs to another register");
        }

        return new CashSessionInfo(
            session.Id,
            session.RegisterId,
            session.BranchId,
            session.Number,
            session.OpenedBy,
            Enum.Parse<CashSessionState>(session.Status.ToString()),
            session.AllowShared,
            session.OpenedAt,
            session.HolderId);
    }

    /// <inheritdoc />
    public async Task<Result<CashSyncOutcome>> RecordSalePaymentsAsync(Guid sessionId, Guid saleId, IReadOnlyList<SalePaymentEntry> payments, Guid terminalId, CancellationToken cancellationToken = default)
    {
        var session = await sessions.LockForSyncAsync(sessionId, cancellationToken);
        if (session is null)
        {
            return Error.From(ErrorCodes.CashSessionInvalid, detail: "The cash session does not exist");
        }

        for (var index = 0; index < payments.Count; index++)
        {
            var payment = payments[index];
            var entry = CashSessionEntry.ForSalePayment(sessionId, saleId, index, payment.MethodId, Enum.Parse<PaymentKind>(payment.Kind.ToString()), payment.Amount, payment.TenderedAmount, payment.ChangeAmount);
            if (entry.IsFailure)
            {
                return entry.Error;
            }

            ledger.Add(entry.Value);
        }

        var late = session.Status == SessionStatus.Closed;
        if (late)
        {
            await RecomputeAsync(session, SaleDocument, saleId, null, terminalId, cancellationToken);
        }
        else
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return new CashSyncOutcome(saleId, late);
    }

    /// <inheritdoc />
    public async Task<Result<CashSyncOutcome>> ApplyMovementAsync(OfflineCashMovement movement, Guid registerId, Guid terminalId, CancellationToken cancellationToken = default)
    {
        var session = await sessions.LockForSyncAsync(movement.CashSessionId, cancellationToken);
        if (session is null)
        {
            return Error.From(ErrorCodes.CashSessionInvalid, detail: "The cash session does not exist");
        }

        if (session.RegisterId != registerId)
        {
            return Error.From(ErrorCodes.CashSessionInvalid, detail: "The cash session belongs to another register");
        }

        if (string.IsNullOrWhiteSpace(movement.Reason))
        {
            return Error.Validation("reason", "is required");
        }

        var reason = await movements.GetReasonAsync(movement.Reason.Trim().ToUpperInvariant(), cancellationToken);
        if (reason is null)
        {
            return Error.Validation("reason", $"unknown reason '{movement.Reason}'", "unknown_reason");
        }

        if (await movements.GetAsync(movement.Id, cancellationToken) is not null)
        {
            return Error.Validation("id", "is already in use", "id_taken");
        }

        var late = session.Status == SessionStatus.Closed;
        var type = movement.Type == OfflineCashMovementType.CashIn ? MovementType.In : MovementType.Out;
        var number = await movements.NextMovementNumberAsync(session.Id, cancellationToken);
        var created = CashMovement.Create(movement.Id, session.Id, number, type, movement.Amount, reason, movement.Note, null, null, null, null, offline: true, lateSync: late);
        if (created.IsFailure)
        {
            return created.Error;
        }

        movements.Add(created.Value);
        var cashMethod = await methods.GetCashMethodAsync(cancellationToken);
        ledger.Add(CashSessionEntry.ForMovement(session.Id, created.Value.Id, type, movement.Amount, cashMethod?.Id));
        if (late)
        {
            await RecomputeAsync(session, MovementDocument, created.Value.Id, movement.UserId, terminalId, cancellationToken);
        }
        else
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        var typeName = type.ToString().ToUpperInvariant();
        await audit.RecordAsync(
            new AuditEntry(
                "cash.movement.recorded",
                "cash_movement",
                created.Value.Id.ToString(),
                After: new { session_id = session.Id, created.Value.Number, type = typeName, amount = movement.Amount, created.Value.ReasonCode, created.Value.Note, offline = true, late_sync = late, source = "offline_sync", operator_claimed_by_terminal = true },
                ActorId: movement.UserId,
                TerminalId: terminalId,
                BranchId: session.BranchId),
            cancellationToken);
        await events.PublishAsync(
            new CashMovementRecorded(created.Value.Id, session.Id, session.BranchId, created.Value.Number, typeName, movement.Amount, created.Value.ReasonCode, null, null),
            session.BranchId,
            cancellationToken);
        return new CashSyncOutcome(created.Value.Id, late);
    }

    /// <summary>
    /// Writes the pending ledger rows and recomputes the figures of the closed session from the ledger. The vault drop of the closing is left out: the
    /// expected cash stored at closing is the one before it.
    /// </summary>
    private async Task RecomputeAsync(CashSession session, string documentType, Guid documentId, Guid? userId, Guid terminalId, CancellationToken cancellationToken)
    {
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var rows = (await ledger.GetRowsAsync(session.Id, cancellationToken)).Where(row => row.Type != EntryType.VaultDrop).ToList();
        var expected = ExpectedCashCalculator.Totals(session.OpeningFloat, rows).ExpectedCash;
        var expectedBefore = session.ExpectedCash;
        var differenceBefore = session.CashDifference;
        var applied = session.ApplyLateSync(expected);
        if (applied.IsFailure)
        {
            throw new InvalidOperationException($"The late sync of the session {session.Id} could not be applied: {applied.Error.Code}");
        }

        // The CASH method of the stored totals is the one the session recorded at closing: the method configured now may be another one, and a rewrite
        // with it would leave the counted row stale. A session closed before that column existed (and that the backfill could not resolve) is never
        // guessed: its figures are recomputed, its per-method totals are left as closed and the audit asks for a manual reconciliation (ADR 0017 section 14).
        var rewritten = session.ClosingCashMethodId is not null;
        if (session.ClosingCashMethodId is { } cashMethodId)
        {
            await sessions.RewriteMethodTotalsAsync(session.Id, cashMethodId, expected, ExpectedCashCalculator.ByMethod(rows), cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        await audit.RecordAsync(
            new AuditEntry(
                "cash.session.late_sync",
                "cash_session",
                session.Id.ToString(),
                Before: new { expected_cash = expectedBefore, cash_difference = differenceBefore },
                After: new { expected_cash = expected, cash_difference = session.CashDifference, difference_before_late_sync = session.DifferenceBeforeLateSync, document_type = documentType, document_id = documentId, method_totals_rewritten = rewritten, source = "offline_sync", operator_claimed_by_terminal = userId is not null },
                ActorId: userId,
                TerminalId: terminalId,
                BranchId: session.BranchId),
            cancellationToken);
        if (!rewritten)
        {
            await RecordUnreconciledAsync(session, documentType, documentId, userId, terminalId, cancellationToken);
        }

        await events.PublishAsync(
            new CashSessionLateSynced(session.Id, session.RegisterId, session.BranchId, documentType, documentId, expected, session.CashDifference!.Value, session.DifferenceBeforeLateSync!.Value),
            session.BranchId,
            cancellationToken);
    }

    /// <summary>Audits a late document of a session whose closing cash method is unknown, with the cash methods among its stored totals, for a manual reconciliation.</summary>
    private async Task RecordUnreconciledAsync(CashSession session, string documentType, Guid documentId, Guid? userId, Guid terminalId, CancellationToken cancellationToken)
    {
        var stored = await sessions.GetMethodTotalsAsync(session.Id, cancellationToken);
        var candidates = (await methods.GetManyAsync(stored.Select(total => total.PaymentMethodId), cancellationToken))
            .Where(method => method.Kind == PaymentKind.Cash)
            .Select(method => method.Id)
            .Order()
            .ToArray();
        await audit.RecordAsync(
            new AuditEntry(
                "cash.session.late_sync_unreconciled",
                "cash_session",
                session.Id.ToString(),
                After: new { session_id = session.Id, branch_id = session.BranchId, document_type = documentType, document_id = documentId, candidate_cash_method_ids = candidates, source = "offline_sync" },
                ActorId: userId,
                TerminalId: terminalId,
                BranchId: session.BranchId),
            cancellationToken);
    }
}
