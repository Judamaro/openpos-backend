// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Products;

/// <summary>A price history row as the API returns it.</summary>
/// <param name="Id">The row.</param>
/// <param name="VariantId">The variant.</param>
/// <param name="OldPrice">The price before the change.</param>
/// <param name="NewPrice">The price after the change.</param>
/// <param name="OldCost">The cost before the change.</param>
/// <param name="NewCost">The cost after the change.</param>
/// <param name="ChangedBy">The user who made the change, or null.</param>
/// <param name="ChangedAt">The instant of the change.</param>
/// <param name="Reason">The reason, or null.</param>
public sealed record PriceHistoryDto(
    Guid Id,
    Guid VariantId,
    [property: MoneyString] decimal OldPrice,
    [property: MoneyString] decimal NewPrice,
    [property: MoneyString] decimal OldCost,
    [property: MoneyString] decimal NewCost,
    Guid? ChangedBy,
    DateTimeOffset ChangedAt,
    string? Reason);
