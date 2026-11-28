// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Contracts.Events;

/// <summary>A cash session was closed.</summary>
/// <param name="SessionId">The session.</param>
/// <param name="RegisterId">The register.</param>
/// <param name="BranchId">The branch of the register.</param>
/// <param name="Number">The sequential number of the session in the register.</param>
/// <param name="OpenedBy">The user that opened the session.</param>
/// <param name="ClosedBy">The user that closed the session.</param>
/// <param name="ExpectedCash">The expected cash.</param>
/// <param name="CountedCash">The counted cash.</param>
/// <param name="CashDifference">Counted minus expected.</param>
/// <param name="FloatLeft">The float left in the drawer.</param>
/// <param name="ApprovedBy">The user that approved a difference beyond the tolerance, or <c>null</c>.</param>
[IntegrationEventType("cash_session.closed")]
public sealed record CashSessionClosed(
    Guid SessionId,
    Guid RegisterId,
    Guid BranchId,
    long Number,
    Guid OpenedBy,
    Guid ClosedBy,
    [property: MoneyString] decimal ExpectedCash,
    [property: MoneyString] decimal CountedCash,
    [property: MoneyString] decimal CashDifference,
    [property: MoneyString] decimal FloatLeft,
    Guid? ApprovedBy) : IIntegrationEvent;
