// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Application.Movements;

/// <summary>A cash movement (CAJ-04). <c>Reversed</c> is derived: a movement is reversed when another one references it.</summary>
/// <param name="Id">The id.</param>
/// <param name="SessionId">The session.</param>
/// <param name="Number">The sequential number.</param>
/// <param name="Type">The type.</param>
/// <param name="Amount">The amount.</param>
/// <param name="ReasonCode">The code of the reason.</param>
/// <param name="Note">The free-form note.</param>
/// <param name="ReferenceType">The type of the referenced document.</param>
/// <param name="ReferenceId">The id of the referenced document.</param>
/// <param name="ReversesId">The movement this one reverses, or <c>null</c>.</param>
/// <param name="ReversedById">The movement that reverses this one, or <c>null</c>.</param>
/// <param name="Reversed">Whether another movement reverses this one.</param>
/// <param name="AuthorizedBy">The user that authorized it, or <c>null</c>.</param>
/// <param name="IsAutomatic">Whether it is the vault drop recorded by the closing.</param>
/// <param name="CreatedAt">When it was created.</param>
/// <param name="CreatedBy">The user that created it.</param>
public sealed record CashMovementDto(
    Guid Id,
    Guid SessionId,
    int Number,
    MovementType Type,
    [property: MoneyString] decimal Amount,
    string ReasonCode,
    string? Note,
    string? ReferenceType,
    Guid? ReferenceId,
    Guid? ReversesId,
    Guid? ReversedById,
    bool Reversed,
    Guid? AuthorizedBy,
    bool IsAutomatic,
    DateTimeOffset CreatedAt,
    Guid? CreatedBy);
