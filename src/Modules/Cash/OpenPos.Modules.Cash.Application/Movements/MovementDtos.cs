// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Modules.Cash.Domain;
using OpenPos.SharedKernel.Json;

namespace OpenPos.Modules.Cash.Application.Movements;

/// <summary>A cash movement (CAJ-04). <c>Reversed</c> is derived: a movement is reversed when another one references it.</summary>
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
