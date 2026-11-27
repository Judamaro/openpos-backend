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
using OpenPos.Modules.Organization.Contracts;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.Time;

namespace OpenPos.Modules.Cash.Application.Sessions;

/// <summary>POST /cash-sessions (CAJ-01). The float is a total, a breakdown by denomination, or both (they must agree).</summary>
[Audited(PermissionCodes.CashSessionOpen)]
public sealed record OpenCashSessionCommand(
    Guid? Id,
    Guid RegisterId,
    decimal? OpeningFloat,
    IReadOnlyList<BreakdownLine>? OpeningBreakdown,
    string? Note,
    string? IdempotencyKey) : ICommand<CashSessionDto>, IIdempotentCommand;

public sealed record GetCashSessionQuery(Guid Id) : IQuery<CashSessionDto>;

/// <summary>The OPEN or CLOSING session of a register; NOT_FOUND (with the suggested float) when there is none.</summary>
public sealed record GetCurrentSessionQuery(Guid RegisterId) : IQuery<CashSessionDto>;

public sealed class OpenCashSessionCommandValidator : AbstractValidator<OpenCashSessionCommand>
{
    public OpenCashSessionCommandValidator()
    {
        RuleFor(x => x.RegisterId).NotEmpty();
        RuleFor(x => x.OpeningFloat).GreaterThanOrEqualTo(0m).When(x => x.OpeningFloat is not null);
        RuleFor(x => x.Note).MaximumLength(500);
        RuleFor(x => x).Must(x => x.OpeningFloat is not null || x.OpeningBreakdown is { Count: > 0 })
            .WithName("opening_float").WithMessage("send opening_float or opening_breakdown");
    }
}

internal sealed class OpenSessionHandlers(
    ICashSessionRepository sessions,
    IRegisterCashSettingsRepository settingsRepository,
    ICashUnitOfWork unitOfWork,
    IBranchDirectory branches,
    BreakdownFactory breakdowns,
    SessionViewBuilder view,
    CashSessionAccess access,
    ICurrentActor actor,
    IClock clock,
    IAuditLog audit,
    IEventBus events) :
    ICommandHandler<OpenCashSessionCommand, CashSessionDto>,
    IQueryHandler<GetCashSessionQuery, CashSessionDto>,
    IQueryHandler<GetCurrentSessionQuery, CashSessionDto>
{
    public async Task<Result<CashSessionDto>> Handle(OpenCashSessionCommand command, CancellationToken cancellationToken)
    {
        if (actor.UserId is not { } userId)
        {
            return Error.From(ErrorCodes.Unauthenticated);
        }

        var register = await branches.GetRegisterAsync(command.RegisterId, cancellationToken);
        if (register is null)
        {
            return Error.NotFound("Register not found");
        }

        if (!register.IsActive)
        {
            return Error.Validation("register_id", "the register is not active", "register_inactive");
        }

        if (actor.RegisterId is { } terminalRegister && terminalRegister != register.Id)
        {
            return Error.From(ErrorCodes.Forbidden, detail: "A terminal can only open the cash session of its own register");
        }

        var breakdown = await breakdowns.BuildAsync(command.OpeningBreakdown, cancellationToken);
        if (breakdown.IsFailure)
        {
            return breakdown.Error;
        }

        var openingFloat = command.OpeningFloat ?? breakdown.Value?.Total;
        if (openingFloat is null)
        {
            return Error.Validation("opening_float", "send opening_float or opening_breakdown", "required");
        }

        // Concurrent openings of the same register queue up here; the loser finds the winner's session. The partial unique index
        // (one OPEN or CLOSING session per register) remains the safety net.
        await sessions.LockRegisterForOpeningAsync(register.Id, cancellationToken);
        var existing = await sessions.GetCurrentForRegisterAsync(register.Id, cancellationToken);
        if (existing is not null)
        {
            return Error.From(ErrorCodes.SessionAlreadyOpen, detail: $"The register already has the session {existing.Number} {existing.Status.ToString().ToUpperInvariant()}")
                .WithExtension("existing_id", existing.Id);
        }

        var settings = await settingsRepository.FindAsync(register.Id, cancellationToken) ?? RegisterCashSettings.DefaultsFor(register.Id);
        var suggested = await sessions.GetSuggestedFloatAsync(register.Id, cancellationToken);
        var number = await sessions.NextNumberAsync(register.Id, cancellationToken);

        var opened = CashSession.Open(command.Id, register.Id, register.BranchId, number, userId, clock.UtcNow, openingFloat.Value, breakdown.Value, suggested, command.Note, settings);
        if (opened.IsFailure)
        {
            return opened.Error;
        }

        var session = opened.Value;
        sessions.Add(session);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var dto = await view.BuildAsync(session, cancellationToken);
        await audit.RecordAsync(
            new AuditEntry(
                "cash.session.opened",
                "cash_session",
                session.Id.ToString(),
                After: new { session.Number, session.RegisterId, session.OpeningFloat, session.SuggestedFloat, session.OpeningNote },
                BranchId: session.BranchId),
            cancellationToken);
        await events.PublishAsync(
            new CashSessionOpened(session.Id, session.RegisterId, session.BranchId, session.Number, session.OpenedBy, session.OpeningFloat, session.SuggestedFloat),
            session.BranchId,
            cancellationToken);
        return dto;
    }

    public async Task<Result<CashSessionDto>> Handle(GetCashSessionQuery query, CancellationToken cancellationToken)
    {
        var session = await sessions.GetAsync(query.Id, cancellationToken);
        if (session is null)
        {
            return Error.NotFound("Cash session not found");
        }

        var allowed = access.EnsureCanView(session);
        return allowed.IsFailure ? allowed.Error : await view.BuildAsync(session, cancellationToken);
    }

    public async Task<Result<CashSessionDto>> Handle(GetCurrentSessionQuery query, CancellationToken cancellationToken)
    {
        var session = await sessions.GetCurrentForRegisterAsync(query.RegisterId, cancellationToken);
        if (session is null)
        {
            var suggested = await sessions.GetSuggestedFloatAsync(query.RegisterId, cancellationToken);
            return Error.NotFound("The register has no open cash session").WithExtension("suggested_float", suggested?.ToString("F4", System.Globalization.CultureInfo.InvariantCulture));
        }

        var allowed = access.EnsureCanView(session);
        return allowed.IsFailure ? allowed.Error : await view.BuildAsync(session, cancellationToken);
    }
}
