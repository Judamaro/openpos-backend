// SPDX-License-Identifier: AGPL-3.0-or-later
using FluentValidation;
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Events;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Application.Abstractions.Security;
using OpenPos.Modules.Cash.Application.Abstractions;
using OpenPos.Modules.Cash.Application.Services;
using OpenPos.Modules.Cash.Contracts.Events;
using OpenPos.Modules.Cash.Domain;
using OpenPos.Modules.Sales.Contracts;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.Time;

namespace OpenPos.Modules.Cash.Application.Sessions;

/// <summary>OPEN to CLOSING (CAJ-02): the session row is locked first, so sales in flight finish and later ones get CASH_SESSION_CLOSED.</summary>
[Audited(PermissionCodes.CashSessionClose)]
public sealed record StartClosingCommand(Guid SessionId) : ICommand<CashSessionDto>;

[Audited(PermissionCodes.CashSessionClose)]
public sealed record CancelClosingCommand(Guid SessionId) : ICommand<CashSessionDto>;

/// <summary>The cashier's count. It can be sent again while the session is CLOSING; the last one counts.</summary>
[Audited(PermissionCodes.CashSessionClose)]
public sealed record DeclareCashCommand(
    Guid SessionId,
    decimal? CountedCash,
    IReadOnlyList<BreakdownLine>? Breakdown,
    IReadOnlyList<MethodCountInput>? MethodCounts,
    decimal? FloatLeft) : ICommand<DeclareResultDto>;

/// <summary>
/// CLOSING to CLOSED. Beyond the tolerance the note is mandatory and <c>cash.difference.approve</c> (or an override token) is required.
/// Records the automatic vault drop of <c>counted - float_left</c>.
/// </summary>
[Audited(PermissionCodes.CashDifferenceApprove)]
public sealed record CloseCashSessionCommand(Guid SessionId, string? Note) : ICommand<CashSessionDto>;

/// <summary>GET /cash-sessions/{id}/z-report: JSON, or a PDF when <paramref name="Pdf"/> is true.</summary>
public sealed record GetZReportQuery(Guid SessionId, bool Pdf) : IQuery<ZReportResult>;

public sealed class DeclareCashCommandValidator : AbstractValidator<DeclareCashCommand>
{
    public DeclareCashCommandValidator()
    {
        RuleFor(x => x.CountedCash).GreaterThanOrEqualTo(0m).When(x => x.CountedCash is not null);
        RuleFor(x => x.FloatLeft).GreaterThanOrEqualTo(0m).When(x => x.FloatLeft is not null);
        RuleFor(x => x).Must(x => x.CountedCash is not null || x.Breakdown is { Count: > 0 })
            .WithName("counted_cash").WithMessage("send counted_cash or breakdown");
    }
}

public sealed class CloseCashSessionCommandValidator : AbstractValidator<CloseCashSessionCommand>
{
    public CloseCashSessionCommandValidator() => RuleFor(x => x.Note).MaximumLength(500);
}

internal sealed class ClosingHandlers(
    ICashSessionRepository sessions,
    ICashLedgerStore ledger,
    IMovementRepository movements,
    IPaymentMethodRepository methods,
    ICashUnitOfWork unitOfWork,
    BreakdownFactory breakdowns,
    SessionViewBuilder view,
    CashSessionAccess access,
    ISalesSessionProbe probe,
    IPermissionEvaluator permissions,
    ICurrentActor actor,
    IClock clock,
    IAuditLog audit,
    IEventBus events) :
    ICommandHandler<StartClosingCommand, CashSessionDto>,
    ICommandHandler<CancelClosingCommand, CashSessionDto>,
    ICommandHandler<DeclareCashCommand, DeclareResultDto>,
    ICommandHandler<CloseCashSessionCommand, CashSessionDto>
{
    public async Task<Result<CashSessionDto>> Handle(StartClosingCommand command, CancellationToken cancellationToken)
    {
        var locked = await LockForOperationAsync(command.SessionId, cancellationToken);
        if (locked.IsFailure)
        {
            return locked.Error;
        }

        var session = locked.Value;
        var started = session.StartClosing(ActorId, clock.UtcNow);
        if (started.IsFailure)
        {
            return started.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("cash.session.closing_started", "cash_session", session.Id.ToString(), BranchId: session.BranchId), cancellationToken);
        return await view.BuildAsync(session, cancellationToken);
    }

    public async Task<Result<CashSessionDto>> Handle(CancelClosingCommand command, CancellationToken cancellationToken)
    {
        var locked = await LockForOperationAsync(command.SessionId, cancellationToken);
        if (locked.IsFailure)
        {
            return locked.Error;
        }

        var session = locked.Value;
        var cancelled = session.CancelClosing();
        if (cancelled.IsFailure)
        {
            return cancelled.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("cash.session.closing_cancelled", "cash_session", session.Id.ToString(), BranchId: session.BranchId), cancellationToken);
        return await view.BuildAsync(session, cancellationToken);
    }

    public async Task<Result<DeclareResultDto>> Handle(DeclareCashCommand command, CancellationToken cancellationToken)
    {
        var locked = await LockForOperationAsync(command.SessionId, cancellationToken);
        if (locked.IsFailure)
        {
            return locked.Error;
        }

        var session = locked.Value;
        if (session.Status != SessionStatus.Closing)
        {
            return Error.From(ErrorCodes.SessionNotClosing, detail: $"The session is {session.Status.ToString().ToUpperInvariant()}: start the closing first");
        }

        var breakdown = await breakdowns.BuildAsync(command.Breakdown, cancellationToken);
        if (breakdown.IsFailure)
        {
            return breakdown.Error;
        }

        var counted = command.CountedCash ?? breakdown.Value?.Total;
        if (counted is null)
        {
            return Error.Validation("counted_cash", "send counted_cash or breakdown", "required");
        }

        var counts = (command.MethodCounts ?? []).Select(c => new MethodCount(c.MethodId, c.Amount)).ToList();
        var known = await methods.GetManyAsync(counts.Select(c => c.MethodId), cancellationToken);
        for (var i = 0; i < counts.Count; i++)
        {
            var method = known.FirstOrDefault(m => m.Id == counts[i].MethodId);
            if (method is null)
            {
                return Error.Validation($"method_counts[{i}].method_id", "unknown payment method", "unknown_method");
            }

            if (method.Kind == PaymentKind.Cash)
            {
                return Error.Validation($"method_counts[{i}].method_id", "the cash is declared in counted_cash", "cash_method");
            }
        }

        var floatLeft = command.FloatLeft ?? 0m;
        var viewOfLedger = await view.LoadLedgerAsync(session, cancellationToken);
        var declared = session.Declare(ActorId, clock.UtcNow, counted.Value, breakdown.Value, counts, floatLeft, viewOfLedger.Totals.ExpectedCash);
        if (declared.IsFailure)
        {
            return declared.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        var methodTotals = await view.MethodTotalsAsync(session, viewOfLedger, hideExpected: false, cancellationToken);
        await audit.RecordAsync(
            new AuditEntry(
                "cash.session.declared",
                "cash_session",
                session.Id.ToString(),
                After: new { counted_cash = counted.Value, float_left = floatLeft, difference = declared.Value.Difference, out_of_tolerance = declared.Value.OutOfTolerance },
                BranchId: session.BranchId),
            cancellationToken);

        return new DeclareResultDto(
            session.Id,
            session.Status,
            declared.Value.ExpectedCash,
            declared.Value.CountedCash,
            declared.Value.Difference,
            declared.Value.Tolerance,
            declared.Value.OutOfTolerance,
            floatLeft,
            counted.Value - floatLeft,
            methodTotals,
            session.Version);
    }

    public async Task<Result<CashSessionDto>> Handle(CloseCashSessionCommand command, CancellationToken cancellationToken)
    {
        var locked = await LockForOperationAsync(command.SessionId, cancellationToken);
        if (locked.IsFailure)
        {
            return locked.Error;
        }

        var session = locked.Value;
        if (session.Status != SessionStatus.Closing)
        {
            return Error.From(ErrorCodes.SessionNotClosing, detail: $"The session is {session.Status.ToString().ToUpperInvariant()}: start the closing first");
        }

        // CAJ-02 RN-3: no DRAFT/PARKED sales and no PENDING payments.
        var blocking = await probe.GetBlockingSalesAsync(session.Id, cancellationToken);
        if (blocking.OpenSaleIds.Count > 0)
        {
            return Error.From(ErrorCodes.OpenSalesPending, detail: $"{blocking.OpenSaleIds.Count} sale(s) are still open (DRAFT or PARKED)")
                .WithExtension("sale_ids", blocking.OpenSaleIds);
        }

        if (blocking.PendingPayments > 0)
        {
            return Error.From(ErrorCodes.PendingPayments, detail: $"{blocking.PendingPayments} payment(s) are still PENDING")
                .WithExtension("pending_payments", blocking.PendingPayments);
        }

        var viewOfLedger = await view.LoadLedgerAsync(session, cancellationToken);
        var expected = viewOfLedger.Totals.ExpectedCash;
        var current = session.CurrentDifference(expected);
        if (current.IsFailure)
        {
            return current.Error;
        }

        Guid? approvedBy = null;
        if (current.Value.OutOfTolerance)
        {
            var decision = await permissions.RequireOrOverrideAsync(PermissionCodes.CashDifferenceApprove, cancellationToken);
            if (decision.IsFailure)
            {
                return decision.Error.Code == ErrorCodes.Forbidden
                    ? Error.From(
                            ErrorCodes.DifferenceApprovalRequired,
                            detail: $"The difference of {current.Value.Difference:0.####} is beyond the tolerance of {session.ClosingTolerance:0.####}: a supervisor must authorize it")
                        .WithExtension("tolerance", session.ClosingTolerance.ToString("F4", System.Globalization.CultureInfo.InvariantCulture))
                    : decision.Error;
            }

            approvedBy = decision.Value.AuthorizedBy ?? actor.UserId;
        }

        var closed = session.Close(ActorId, clock.UtcNow, expected, command.Note, approvedBy);
        if (closed.IsFailure)
        {
            return closed.Error;
        }

        await WriteMethodTotalsAsync(session, viewOfLedger, cancellationToken);
        await RecordVaultDropAsync(session, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var difference = closed.Value;
        await audit.RecordAsync(
            new AuditEntry(
                "cash.session.closed",
                "cash_session",
                session.Id.ToString(),
                After: new
                {
                    session.Number,
                    expected_cash = expected,
                    counted_cash = session.CountedCash,
                    cash_difference = difference.Difference,
                    float_left = session.FloatLeft,
                    out_of_tolerance = difference.OutOfTolerance,
                    approved_by = approvedBy,
                    session.ClosingNote,
                },
                AuthorizedBy: approvedBy is { } approver && approver != actor.UserId ? approver : null,
                BranchId: session.BranchId),
            cancellationToken);
        await events.PublishAsync(
            new CashSessionClosed(session.Id, session.RegisterId, session.BranchId, session.Number, session.OpenedBy, ActorId, expected, session.CountedCash!.Value, difference.Difference, session.FloatLeft ?? 0m, approvedBy),
            session.BranchId,
            cancellationToken);
        if (difference.Difference != 0)
        {
            await events.PublishAsync(
                new CashSessionDifferenceDetected(session.Id, session.RegisterId, session.BranchId, session.OpenedBy, difference.Difference, session.ClosingTolerance, difference.OutOfTolerance, approvedBy),
                session.BranchId,
                cancellationToken);
        }

        return await view.BuildAsync(session, cancellationToken);
    }

    private Guid ActorId => actor.UserId ?? Guid.Empty;

    private async Task<Result<CashSession>> LockForOperationAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var session = await sessions.LockAsync(sessionId, cancellationToken);
        if (session is null)
        {
            return Error.NotFound("Cash session not found");
        }

        var allowed = access.EnsureCanOperate(session);
        return allowed.IsFailure ? allowed.Error : session;
    }

    /// <summary>The method totals of a closed session: the cash row and every non-cash method that had activity or was declared.</summary>
    private async Task WriteMethodTotalsAsync(CashSession session, SessionLedgerView ledgerView, CancellationToken cancellationToken)
    {
        if (await methods.GetCashMethodAsync(cancellationToken) is { } cashMethod)
        {
            sessions.Add(CashSessionMethodTotal.Create(session.Id, cashMethod.Id, session.ExpectedCash!.Value, session.CountedCash!.Value));
        }

        var declared = session.DeclaredMethodCounts.ToDictionary(c => c.MethodId, c => c.Amount);
        foreach (var id in ledgerView.NonCashExpected.Select(m => m.MethodId).Union(declared.Keys).Distinct())
        {
            var expected = ledgerView.NonCashExpected.FirstOrDefault(m => m.MethodId == id)?.Expected ?? 0m;
            sessions.Add(CashSessionMethodTotal.Create(session.Id, id, expected, declared.TryGetValue(id, out var counted) ? counted : 0m));
        }
    }

    /// <summary>CAJ-02 RN-5: what is left after the float goes to the vault, as an automatic movement of the session.</summary>
    private async Task RecordVaultDropAsync(CashSession session, CancellationToken cancellationToken)
    {
        var amount = session.CountedCash!.Value - (session.FloatLeft ?? 0m);
        if (amount <= 0)
        {
            return;
        }

        var reason = await movements.GetReasonAsync(CashMovementReason.VaultDrop, cancellationToken);
        if (reason is null)
        {
            return;
        }

        var number = await movements.NextMovementNumberAsync(session.Id, cancellationToken);
        var drop = CashMovement.Create(null, session.Id, number, MovementType.Out, amount, reason, "Retiro automático a bóveda al cierre de caja", null, null, null, session.ApprovedBy, isAutomatic: true);
        if (drop.IsFailure)
        {
            throw new InvalidOperationException($"The automatic vault drop could not be created: {drop.Error.Code}");
        }

        movements.Add(drop.Value);
        var cashMethod = await methods.GetCashMethodAsync(cancellationToken);
        ledger.Add(CashSessionEntry.ForVaultDrop(session.Id, drop.Value.Id, amount, cashMethod?.Id));
    }
}
