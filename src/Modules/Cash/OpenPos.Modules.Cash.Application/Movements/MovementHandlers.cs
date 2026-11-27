// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Globalization;
using FluentValidation;
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Events;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Application.Abstractions.Security;
using OpenPos.Modules.Cash.Application.Abstractions;
using OpenPos.Modules.Cash.Application.Services;
using OpenPos.Modules.Cash.Contracts.Events;
using OpenPos.Modules.Cash.Domain;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Cash.Application.Movements;

/// <summary>
/// POST /cash-sessions/{id}/movements (CAJ-04): money in or out of the drawer. A withdrawal cannot exceed the expected cash and, above the
/// register's threshold, needs <c>cash.movement.approve</c> or an override.
/// </summary>
[Audited(PermissionCodes.CashMovementApprove)]
public sealed record RecordCashMovementCommand(
    Guid SessionId,
    Guid? Id,
    MovementType Type,
    decimal Amount,
    string? ReasonCode,
    string? Note,
    string? ReferenceType,
    Guid? ReferenceId,
    string? IdempotencyKey) : ICommand<CashMovementDto>, IIdempotentCommand;

/// <summary>POST /cash-movements/{id}/reverse: records the inverse movement that references the original (CAJ-04 RN-5).</summary>
[Audited(PermissionCodes.CashMovementApprove)]
public sealed record ReverseCashMovementCommand(Guid MovementId, string? Note, string? IdempotencyKey) : ICommand<CashMovementDto>, IIdempotentCommand;

public sealed record ListCashMovementsQuery(Guid SessionId) : IQuery<IReadOnlyList<CashMovementDto>>;

public sealed class RecordCashMovementCommandValidator : AbstractValidator<RecordCashMovementCommand>
{
    public RecordCashMovementCommandValidator()
    {
        RuleFor(x => x.Amount).GreaterThan(0m);
        RuleFor(x => x.Note).MaximumLength(500);
        RuleFor(x => x.ReferenceType).MaximumLength(40);
    }
}

internal sealed class MovementHandlers(
    ICashSessionRepository sessions,
    ICashLedgerStore ledger,
    IMovementRepository movements,
    IPaymentMethodRepository methods,
    IRegisterCashSettingsRepository settingsRepository,
    ICashQueries queries,
    ICashUnitOfWork unitOfWork,
    CashSessionAccess access,
    IPermissionEvaluator permissions,
    ICurrentActor actor,
    IAuditLog audit,
    IEventBus events) :
    ICommandHandler<RecordCashMovementCommand, CashMovementDto>,
    ICommandHandler<ReverseCashMovementCommand, CashMovementDto>,
    IQueryHandler<ListCashMovementsQuery, IReadOnlyList<CashMovementDto>>
{
    public async Task<Result<IReadOnlyList<CashMovementDto>>> Handle(ListCashMovementsQuery query, CancellationToken cancellationToken)
    {
        var session = await sessions.GetAsync(query.SessionId, cancellationToken);
        if (session is null)
        {
            return Error.NotFound("Cash session not found");
        }

        var allowed = access.EnsureCanView(session);
        return allowed.IsFailure ? allowed.Error : Result<IReadOnlyList<CashMovementDto>>.Success(await queries.ListMovementsAsync(session.Id, cancellationToken));
    }

    public async Task<Result<CashMovementDto>> Handle(RecordCashMovementCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.ReasonCode))
        {
            return Error.From(ErrorCodes.ReasonRequired, detail: "reason_code is required");
        }

        var session = await sessions.LockAsync(command.SessionId, cancellationToken);
        if (session is null)
        {
            return Error.NotFound("Cash session not found");
        }

        var allowed = access.EnsureCanOperate(session);
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        var open = session.EnsureOpen();
        if (open.IsFailure)
        {
            return open.Error;
        }

        var reason = await movements.GetReasonAsync(command.ReasonCode.Trim().ToUpperInvariant(), cancellationToken);
        if (reason is null)
        {
            return Error.Validation("reason_code", $"unknown reason '{command.ReasonCode}'", "unknown_reason");
        }

        if (command.Id is { } requestedId && await movements.GetAsync(requestedId, cancellationToken) is not null)
        {
            return Error.Validation("id", "is already in use", "id_taken");
        }

        return await RecordAsync(session, command.Id, command.Type, command.Amount, reason, command.Note, command.ReferenceType, command.ReferenceId, null, cancellationToken);
    }

    public async Task<Result<CashMovementDto>> Handle(ReverseCashMovementCommand command, CancellationToken cancellationToken)
    {
        var original = await movements.GetAsync(command.MovementId, cancellationToken);
        if (original is null)
        {
            return Error.NotFound("Cash movement not found");
        }

        var session = await sessions.LockAsync(original.SessionId, cancellationToken);
        if (session is null)
        {
            return Error.NotFound("Cash session not found");
        }

        var allowed = access.EnsureCanOperate(session);
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        // A closed session is immutable (CAJ-02 RN-6): its movements cannot be corrected any more.
        var open = session.EnsureOpen();
        if (open.IsFailure)
        {
            return open.Error;
        }

        if (original.ReversesId is not null)
        {
            return Error.From(ErrorCodes.InvalidState, detail: "A reversal cannot be reversed");
        }

        if (original.IsAutomatic)
        {
            return Error.From(ErrorCodes.InvalidState, detail: "The automatic vault drop of a closing cannot be reversed");
        }

        if (await movements.GetReversalAsync(original.Id, cancellationToken) is not null)
        {
            return Error.From(ErrorCodes.InvalidState, detail: "The movement was already reversed");
        }

        var reason = await movements.GetReasonAsync(original.ReasonCode, cancellationToken);
        if (reason is null)
        {
            return Error.Validation("reason_code", $"unknown reason '{original.ReasonCode}'", "unknown_reason");
        }

        var note = string.IsNullOrWhiteSpace(command.Note)
            ? $"Reversal of movement {original.Number}"
            : $"Reversal of movement {original.Number}: {command.Note.Trim()}";
        return await RecordAsync(session, null, original.InverseType, original.Amount, reason, note, null, null, original.Id, cancellationToken);
    }

    private async Task<Result<CashMovementDto>> RecordAsync(
        CashSession session,
        Guid? id,
        MovementType type,
        decimal amount,
        CashMovementReason reason,
        string? note,
        string? referenceType,
        Guid? referenceId,
        Guid? reversesId,
        CancellationToken cancellationToken)
    {
        var number = await movements.NextMovementNumberAsync(session.Id, cancellationToken);
        Guid? authorizedBy = null;
        var settings = await settingsRepository.FindAsync(session.RegisterId, cancellationToken) ?? RegisterCashSettings.DefaultsFor(session.RegisterId);

        if (type == MovementType.Out)
        {
            // CAJ-04 RN-2: a withdrawal cannot exceed the cash the ledger says is in the drawer.
            var rows = await ledger.GetRowsAsync(session.Id, cancellationToken);
            var expected = ExpectedCashCalculator.Totals(session.OpeningFloat, rows).ExpectedCash;
            if (amount > expected)
            {
                return Error.From(ErrorCodes.InsufficientCash, detail: "The withdrawal is larger than the cash in the drawer");
            }

            if (settings.WithdrawalNeedsApproval(amount))
            {
                var decision = await permissions.RequireOrOverrideAsync(PermissionCodes.CashMovementApprove, cancellationToken);
                if (decision.IsFailure)
                {
                    return decision.Error.Code == ErrorCodes.Forbidden
                        ? Error.From(ErrorCodes.CashMovementApprovalRequired, detail: $"Withdrawals above {settings.WithdrawalApprovalThreshold:0.####} need the approval of a supervisor")
                            .WithExtension("threshold", settings.WithdrawalApprovalThreshold?.ToString("F4", CultureInfo.InvariantCulture))
                            .WithExtension("amount", amount.ToString("F4", CultureInfo.InvariantCulture))
                        : decision.Error;
                }

                authorizedBy = decision.Value.AuthorizedBy ?? actor.UserId;
            }
        }

        var created = CashMovement.Create(id, session.Id, number, type, amount, reason, note, referenceType, referenceId, reversesId, authorizedBy);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var movement = created.Value;
        movements.Add(movement);
        var cashMethod = await methods.GetCashMethodAsync(cancellationToken);
        ledger.Add(CashSessionEntry.ForMovement(session.Id, movement.Id, type, amount, cashMethod?.Id));
        await unitOfWork.SaveChangesAsync(cancellationToken);

        await audit.RecordAsync(
            new AuditEntry(
                reversesId is null ? "cash.movement.recorded" : "cash.movement.reversed",
                "cash_movement",
                movement.Id.ToString(),
                After: new { session_id = session.Id, movement.Number, type = type.ToString().ToUpperInvariant(), amount, movement.ReasonCode, movement.Note, reverses_id = reversesId },
                AuthorizedBy: authorizedBy is { } approver && approver != actor.UserId ? approver : null,
                BranchId: session.BranchId),
            cancellationToken);
        await events.PublishAsync(
            new CashMovementRecorded(movement.Id, session.Id, session.BranchId, movement.Number, type.ToString().ToUpperInvariant(), amount, movement.ReasonCode, reversesId, authorizedBy),
            session.BranchId,
            cancellationToken);

        var dtos = await queries.ListMovementsAsync(session.Id, cancellationToken);
        return dtos.First(d => d.Id == movement.Id);
    }
}
