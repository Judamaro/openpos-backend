// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Application.Sessions;

/// <summary>POST /cash-sessions (CAJ-01). The float is a total, a breakdown by denomination, or both (they must agree).</summary>
[Audited(PermissionCodes.CashSessionOpen)]
public sealed record OpenCashSessionCommand(
    [property: ClientGeneratedId] Guid? Id,
    Guid RegisterId,
    decimal? OpeningFloat,
    IReadOnlyList<BreakdownLine>? OpeningBreakdown,
    string? Note,
    string? IdempotencyKey) : ICommand<CashSessionDto>, IIdempotentCommand;

/// <summary>GET /cash-sessions/{id}.</summary>
public sealed record GetCashSessionQuery(Guid Id) : IQuery<CashSessionDto>;

/// <summary>The OPEN or CLOSING session of a register; NOT_FOUND (with the suggested float) when there is none.</summary>
public sealed record GetCurrentSessionQuery(Guid RegisterId) : IQuery<CashSessionDto>;

/// <summary>Validates the shape of <see cref="OpenCashSessionCommand"/>.</summary>
internal sealed class OpenCashSessionCommandValidator : AbstractValidator<OpenCashSessionCommand>
{
    /// <summary>Initializes a new instance of the <see cref="OpenCashSessionCommandValidator"/> class.</summary>
    public OpenCashSessionCommandValidator()
    {
        RuleFor(command => command.RegisterId).NotEmpty();
        RuleFor(command => command.OpeningFloat).GreaterThanOrEqualTo(0m).When(command => command.OpeningFloat is not null);
        RuleFor(command => command.Note).MaximumLength(500);
        RuleFor(command => command).Must(command => command.OpeningFloat is not null || command.OpeningBreakdown is { Count: > 0 })
            .WithName("opening_float").WithMessage("send opening_float or opening_breakdown");
    }
}

/// <summary>Handlers of the opening and the reading of cash sessions (CAJ-01).</summary>
/// <param name="sessions">The cash sessions.</param>
/// <param name="settingsRepository">The per-register cash settings.</param>
/// <param name="unitOfWork">The unit of work.</param>
/// <param name="branches">The branches and registers of the organization.</param>
/// <param name="breakdowns">Builds the breakdowns sent by the client.</param>
/// <param name="view">Builds the session views.</param>
/// <param name="access">Decides who may see a session.</param>
/// <param name="actor">The caller.</param>
/// <param name="clock">The clock.</param>
/// <param name="audit">The audit log.</param>
/// <param name="events">The event bus.</param>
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
    /// <inheritdoc />
    public async Task<Result<CashSessionDto>> Handle(OpenCashSessionCommand command, CancellationToken cancellationToken)
    {
        if (actor.UserId is not { } userId)
        {
            return CashSessionErrors.Unauthenticated();
        }

        // FOR SHARE on the register row: deactivating the register (FOR UPDATE) cannot interleave with this opening.
        var register = await branches.GetRegisterSharedLockAsync(command.RegisterId, cancellationToken);
        if (register is null)
        {
            return RegisterCashSettingsErrors.RegisterNotFound();
        }

        if (!register.IsActive)
        {
            return CashSessionErrors.RegisterInactive();
        }

        if (actor.RegisterId is { } terminalRegister && terminalRegister != register.Id)
        {
            return CashSessionErrors.TerminalRegisterMismatch();
        }

        var breakdown = await breakdowns.BuildAsync(command.OpeningBreakdown, cancellationToken);
        if (breakdown.IsFailure)
        {
            return breakdown.Error;
        }

        var openingFloat = command.OpeningFloat ?? breakdown.Value?.Total;
        if (openingFloat is null)
        {
            return CashSessionErrors.OpeningFloatRequired();
        }

        // Concurrent openings of the same register queue up here; the loser finds the winner's session. The partial unique index
        // (one OPEN or CLOSING session per register) remains the safety net.
        await sessions.LockRegisterForOpeningAsync(register.Id, cancellationToken);
        var existing = await sessions.GetCurrentForRegisterAsync(register.Id, cancellationToken);
        if (existing is not null)
        {
            return CashSessionErrors.AlreadyOpen(existing.Id, existing.Number, existing.Status);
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

    /// <inheritdoc />
    public async Task<Result<CashSessionDto>> Handle(GetCashSessionQuery query, CancellationToken cancellationToken)
    {
        var session = await sessions.GetAsync(query.Id, cancellationToken);
        if (session is null)
        {
            return CashSessionErrors.NotFound();
        }

        var allowed = access.EnsureCanView(session);
        return allowed.IsFailure ? allowed.Error : await view.BuildAsync(session, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<CashSessionDto>> Handle(GetCurrentSessionQuery query, CancellationToken cancellationToken)
    {
        var session = await sessions.GetCurrentForRegisterAsync(query.RegisterId, cancellationToken);
        if (session is null)
        {
            var suggested = await sessions.GetSuggestedFloatAsync(query.RegisterId, cancellationToken);
            return CashSessionErrors.NoOpenSession(suggested);
        }

        var allowed = access.EnsureCanView(session);
        return allowed.IsFailure ? allowed.Error : await view.BuildAsync(session, cancellationToken);
    }
}
