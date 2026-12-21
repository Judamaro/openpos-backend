// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Application.Sessions;

/// <summary>
/// POST /registers/{id}/current-session/release: frees the OPEN session of a register from its cashier without closing it, so another
/// cashier can take it. Needs <c>cash.session.release</c> (or an override token). Addressed by register: whoever is at the till may not see
/// the session (it is someone else's) and still ask a supervisor to release it.
/// </summary>
/// <param name="RegisterId">The register.</param>
[Audited(PermissionCodes.CashSessionRelease)]
public sealed record ReleaseCashSessionCommand(Guid RegisterId) : ICommand<CashSessionDto>;

/// <summary>POST /cash-sessions/{id}/claim: the caller takes a released session of the register it works on and sells in it.</summary>
/// <param name="SessionId">The session.</param>
[Audited(PermissionCodes.CashSessionOpen)]
public sealed record ClaimCashSessionCommand(Guid SessionId) : ICommand<CashSessionDto>;

/// <summary>Handlers of who holds an open session: release it and take it.</summary>
/// <param name="sessions">The cash sessions.</param>
/// <param name="unitOfWork">The unit of work.</param>
/// <param name="view">Builds the session views.</param>
/// <param name="permissions">The permissions of the caller.</param>
/// <param name="actor">The caller.</param>
/// <param name="audit">The audit log.</param>
internal sealed class HolderHandlers(
    ICashSessionRepository sessions,
    ICashUnitOfWork unitOfWork,
    SessionViewBuilder view,
    IPermissionEvaluator permissions,
    ICurrentActor actor,
    IAuditLog audit) :
    ICommandHandler<ReleaseCashSessionCommand, CashSessionDto>,
    ICommandHandler<ClaimCashSessionCommand, CashSessionDto>
{
    /// <inheritdoc />
    public async Task<Result<CashSessionDto>> Handle(ReleaseCashSessionCommand command, CancellationToken cancellationToken)
    {
        var current = await sessions.GetCurrentForRegisterAsync(command.RegisterId, cancellationToken);
        if (current is null)
        {
            return CashSessionErrors.NotFound();
        }

        var decision = await permissions.RequireOrOverrideAsync(PermissionCodes.CashSessionRelease, cancellationToken);
        if (decision.IsFailure)
        {
            return decision.Error;
        }

        var session = await sessions.LockAsync(current.Id, cancellationToken);
        if (session is null)
        {
            return CashSessionErrors.NotFound();
        }

        var previousHolder = session.HolderId;
        var released = session.Release();
        if (released.IsFailure)
        {
            return released.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry(
                "cash.session.released",
                "cash_session",
                session.Id.ToString(),
                Before: new { holder_id = previousHolder },
                After: new { holder_id = (Guid?)null },
                AuthorizedBy: decision.Value.AuthorizedBy ?? actor.UserId,
                BranchId: session.BranchId),
            cancellationToken);
        return await view.BuildAsync(session, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<CashSessionDto>> Handle(ClaimCashSessionCommand command, CancellationToken cancellationToken)
    {
        if (actor.UserId is not { } userId)
        {
            return CashSessionErrors.Unauthenticated();
        }

        var session = await sessions.LockAsync(command.SessionId, cancellationToken);
        if (session is null)
        {
            return CashSessionErrors.NotFound();
        }

        if (actor.RegisterId is { } terminalRegister && terminalRegister != session.RegisterId)
        {
            return CashSessionErrors.TerminalRegisterMismatch();
        }

        var claimed = session.Claim(userId);
        if (claimed.IsFailure)
        {
            return claimed.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry("cash.session.claimed", "cash_session", session.Id.ToString(), After: new { holder_id = userId }, BranchId: session.BranchId),
            cancellationToken);
        return await view.BuildAsync(session, cancellationToken);
    }
}
