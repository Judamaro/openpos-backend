// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Application.Services;

/// <summary>
/// Who may look at or operate a session (CAJ-01 RN-4, CAJ-03 RN-4). Its holder (the opener, or whoever took it after a release) always can;
/// other cashiers can when the session is shared (the register allows it and they hold <c>cash.session.use_shared</c> on that register);
/// supervisors by their own permissions. A released session can be seen by the cashiers of its register, so they can take it.
/// </summary>
internal sealed class CashSessionAccess(ICurrentActor actor, IPermissionEvaluator permissions)
{
    private bool IsHolder(CashSession session) => actor.UserId is { } user && user == session.HolderId;

    private bool CanClaim(CashSession session) =>
        session.IsReleased
        && (actor.RegisterId is null || actor.RegisterId == session.RegisterId)
        && permissions.Has(PermissionCodes.CashSessionOpen);

    private bool IsSharedParticipant(CashSession session) =>
        session.AllowShared && actor.RegisterId == session.RegisterId && permissions.Has(PermissionCodes.CashSessionUseShared);

    /// <summary>Tells whether the current actor may see the session.</summary>
    /// <param name="session">The cash session.</param>
    /// <returns>True when allowed.</returns>
    public bool CanView(CashSession session) =>
        IsHolder(session)
        || IsSharedParticipant(session)
        || CanClaim(session)
        || permissions.Has(PermissionCodes.ReportsCashRead)
        || permissions.Has(PermissionCodes.CashDifferenceApprove);

    /// <summary>Tells whether the current actor may operate the session.</summary>
    /// <param name="session">The cash session.</param>
    /// <returns>True when allowed.</returns>
    public bool CanOperate(CashSession session) =>
        IsHolder(session)
        || IsSharedParticipant(session)
        || permissions.Has(PermissionCodes.CashDifferenceApprove)
        || permissions.Has(PermissionCodes.CashMovementApprove);

    /// <summary>Blind close (CAJ-02 RN-1): expected amounts are hidden while the session is OPEN or CLOSING, except for approvers.</summary>
    public bool CanSeeExpected(CashSession session) =>
        !session.BlindClose || session.Status == SessionStatus.Closed || permissions.Has(PermissionCodes.CashDifferenceApprove);

    /// <summary>Checks that the current actor may see the session.</summary>
    /// <param name="session">The cash session.</param>
    /// <returns>Success, or a forbidden error.</returns>
    public Result EnsureCanView(CashSession session) =>
        CanView(session) ? Result.Success() : Error.From(ErrorCodes.Forbidden, detail: "Only the cashier of the session or a supervisor can see it");

    /// <summary>Checks that the current actor may operate the session.</summary>
    /// <param name="session">The cash session.</param>
    /// <returns>Success, or a forbidden error.</returns>
    public Result EnsureCanOperate(CashSession session) =>
        CanOperate(session) ? Result.Success() : Error.From(ErrorCodes.Forbidden, detail: "Only the cashier of the session (or a cashier of a shared session) or a supervisor can operate it");
}
