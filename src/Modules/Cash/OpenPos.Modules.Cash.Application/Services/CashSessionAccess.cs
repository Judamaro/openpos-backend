// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Application.Services;

/// <summary>
/// Who may look at or operate a session (CAJ-01 RN-4, CAJ-03 RN-4). The opener always can; other cashiers can when the session is shared
/// (the register allows it and they hold <c>cash.session.use_shared</c> on that register); supervisors by their own permissions.
/// </summary>
internal sealed class CashSessionAccess(ICurrentActor actor, IPermissionEvaluator permissions)
{
    private bool IsOpener(CashSession session) => actor.UserId is { } user && user == session.OpenedBy;

    private bool IsSharedParticipant(CashSession session) =>
        session.AllowShared && actor.RegisterId == session.RegisterId && permissions.Has(PermissionCodes.CashSessionUseShared);

    /// <summary>Tells whether the current actor may see the session.</summary>
    /// <param name="session">The cash session.</param>
    /// <returns>True when allowed.</returns>
    public bool CanView(CashSession session) =>
        IsOpener(session)
        || IsSharedParticipant(session)
        || permissions.Has(PermissionCodes.ReportsCashRead)
        || permissions.Has(PermissionCodes.CashDifferenceApprove);

    /// <summary>Tells whether the current actor may operate the session.</summary>
    /// <param name="session">The cash session.</param>
    /// <returns>True when allowed.</returns>
    public bool CanOperate(CashSession session) =>
        IsOpener(session)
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
