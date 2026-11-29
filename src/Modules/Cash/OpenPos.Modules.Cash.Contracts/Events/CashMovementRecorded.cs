// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Contracts.Events;

/// <summary>A cash movement was recorded in a session.</summary>
/// <param name="MovementId">The movement.</param>
/// <param name="SessionId">The session.</param>
/// <param name="BranchId">The branch of the register.</param>
/// <param name="Number">The sequential number inside the session.</param>
/// <param name="Type">The direction: <c>IN</c> or <c>OUT</c>.</param>
/// <param name="Amount">The positive amount.</param>
/// <param name="ReasonCode">The code of the reason.</param>
/// <param name="ReversesId">The movement this one reverses, or <c>null</c>.</param>
/// <param name="AuthorizedBy">The user that authorized the movement, or <c>null</c>.</param>
[IntegrationEventType("cash.movement_recorded")]
public sealed record CashMovementRecorded(
    Guid MovementId,
    Guid SessionId,
    Guid BranchId,
    int Number,
    string Type,
    [property: MoneyString] decimal Amount,
    string ReasonCode,
    Guid? ReversesId,
    Guid? AuthorizedBy) : IIntegrationEvent;
