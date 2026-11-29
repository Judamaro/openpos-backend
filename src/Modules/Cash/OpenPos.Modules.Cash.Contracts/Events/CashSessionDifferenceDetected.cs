// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Contracts.Events;

/// <summary>The closing difference is not zero (published together with <c>cash_session.closed</c>).</summary>
/// <param name="SessionId">The session.</param>
/// <param name="RegisterId">The register.</param>
/// <param name="BranchId">The branch of the register.</param>
/// <param name="OpenedBy">The user that opened the session.</param>
/// <param name="CashDifference">Counted minus expected.</param>
/// <param name="Tolerance">The closing tolerance of the session.</param>
/// <param name="OutOfTolerance">Whether the difference is beyond the tolerance.</param>
/// <param name="ApprovedBy">The user that approved the difference, or <c>null</c>.</param>
[IntegrationEventType("cash_session.difference_detected")]
public sealed record CashSessionDifferenceDetected(
    Guid SessionId,
    Guid RegisterId,
    Guid BranchId,
    Guid OpenedBy,
    [property: MoneyString] decimal CashDifference,
    [property: MoneyString] decimal Tolerance,
    bool OutOfTolerance,
    Guid? ApprovedBy) : IIntegrationEvent;
