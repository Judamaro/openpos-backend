// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Events;

namespace OpenPos.Modules.Cash.Contracts.Events;

[IntegrationEventType("cash_session.opened")]
public sealed record CashSessionOpened(
    Guid SessionId,
    Guid RegisterId,
    Guid BranchId,
    long Number,
    Guid OpenedBy,
    decimal OpeningFloat,
    decimal? SuggestedFloat) : IIntegrationEvent;

[IntegrationEventType("cash_session.closed")]
public sealed record CashSessionClosed(
    Guid SessionId,
    Guid RegisterId,
    Guid BranchId,
    long Number,
    Guid OpenedBy,
    Guid ClosedBy,
    decimal ExpectedCash,
    decimal CountedCash,
    decimal CashDifference,
    decimal FloatLeft,
    Guid? ApprovedBy) : IIntegrationEvent;

/// <summary>The closing difference is not zero (published together with <c>cash_session.closed</c>).</summary>
[IntegrationEventType("cash_session.difference_detected")]
public sealed record CashSessionDifferenceDetected(
    Guid SessionId,
    Guid RegisterId,
    Guid BranchId,
    Guid OpenedBy,
    decimal CashDifference,
    decimal Tolerance,
    bool OutOfTolerance,
    Guid? ApprovedBy) : IIntegrationEvent;

[IntegrationEventType("cash.movement_recorded")]
public sealed record CashMovementRecorded(
    Guid MovementId,
    Guid SessionId,
    Guid BranchId,
    int Number,
    string Type,
    decimal Amount,
    string ReasonCode,
    Guid? ReversesId,
    Guid? AuthorizedBy) : IIntegrationEvent;
