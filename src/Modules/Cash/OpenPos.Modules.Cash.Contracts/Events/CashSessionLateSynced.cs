// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Contracts.Events;

/// <summary>An operation queued offline reached a cash session that was already closed: the session recomputed its expected cash and its difference (OFF-02 RN-9).</summary>
/// <param name="SessionId">The session.</param>
/// <param name="RegisterId">The register.</param>
/// <param name="BranchId">The branch of the register.</param>
/// <param name="DocumentType">What arrived late: <c>SALE</c> or <c>CASH_MOVEMENT</c>.</param>
/// <param name="DocumentId">The sale or the movement.</param>
/// <param name="ExpectedCash">The expected cash after the late document.</param>
/// <param name="CashDifference">Counted minus expected after the late document.</param>
/// <param name="DifferenceBeforeLateSync">The difference the session closed with, before any late document.</param>
[IntegrationEventType("cash.session_late_synced")]
public sealed record CashSessionLateSynced(
    Guid SessionId,
    Guid RegisterId,
    Guid BranchId,
    string DocumentType,
    Guid DocumentId,
    [property: MoneyString] decimal ExpectedCash,
    [property: MoneyString] decimal CashDifference,
    [property: MoneyString] decimal DifferenceBeforeLateSync) : IIntegrationEvent;
