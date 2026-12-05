// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Endpoints;

/// <summary>POST /customers/{id}/loyalty/adjustments body.</summary>
/// <param name="Points">The signed points.</param>
/// <param name="Reason">The reason.</param>
public sealed record AdjustLoyaltyRequest(int Points, string? Reason);

/// <summary>PATCH /settings/loyalty body.</summary>
/// <param name="Enabled">Whether the program is on.</param>
/// <param name="AmountPerPoint">How much of the total paid earns one point.</param>
/// <param name="PointValue">What a point is worth when redeemed.</param>
/// <param name="MinPointsToRedeem">The fewest points that can be redeemed.</param>
public sealed record LoyaltySettingsRequest(bool? Enabled, [property: MoneyString] decimal? AmountPerPoint, [property: MoneyString] decimal? PointValue, int? MinPointsToRedeem);
