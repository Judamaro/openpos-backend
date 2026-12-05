// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.Loyalty;

/// <summary>GET /customers/{id}/loyalty: the points balance and the ledger, newest first (CLI-03).</summary>
/// <param name="CustomerId">The customer.</param>
/// <param name="Cursor">The cursor of the page.</param>
/// <param name="Limit">The page size.</param>
public sealed record GetCustomerLoyaltyQuery(Guid CustomerId, string? Cursor, int? Limit) : IQuery<LoyaltyAccountDto>;

/// <summary>POST /customers/{id}/loyalty/adjustments: a correction of the points, positive or negative, with a reason (CLI-03 RN-2).</summary>
/// <param name="CustomerId">The customer.</param>
/// <param name="Points">The signed points.</param>
/// <param name="Reason">Why the balance is corrected.</param>
[Audited(PermissionCodes.CustomersCreditManage)]
public sealed record AdjustCustomerLoyaltyCommand(Guid CustomerId, int Points, string? Reason) : ICommand<LoyaltyMovementDto>;

/// <summary>GET /settings/loyalty.</summary>
public sealed record GetLoyaltySettingsQuery : IQuery<LoyaltySettingsDto>;

/// <summary>PATCH /settings/loyalty (CLI-03 RN-1); what is not sent stays.</summary>
/// <param name="Enabled">Whether the program is on.</param>
/// <param name="AmountPerPoint">How much of the total paid earns one point.</param>
/// <param name="PointValue">What a point is worth when redeemed.</param>
/// <param name="MinPointsToRedeem">The fewest points that can be redeemed.</param>
public sealed record UpdateLoyaltySettingsCommand(bool? Enabled, decimal? AmountPerPoint, decimal? PointValue, int? MinPointsToRedeem) : ICommand<LoyaltySettingsDto>;

/// <summary>A line of the loyalty ledger as the API shows it.</summary>
/// <param name="Id">The line.</param>
/// <param name="Type">EARN, REDEEM, REVERSAL, REFUND or ADJUSTMENT.</param>
/// <param name="Points">The signed points.</param>
/// <param name="BalanceAfter">The points the customer had after the line.</param>
/// <param name="SaleId">The sale of an earn, redemption, reversal or refund.</param>
/// <param name="Note">The reason of an adjustment.</param>
/// <param name="CreatedAt">When the line was written.</param>
/// <param name="CreatedBy">Who wrote it.</param>
public sealed record LoyaltyEntryDto(Guid Id, string Type, int Points, int BalanceAfter, Guid? SaleId, string? Note, DateTimeOffset CreatedAt, Guid? CreatedBy)
{
    /// <summary>Projects a ledger line.</summary>
    /// <param name="entry">The line.</param>
    /// <returns>The DTO.</returns>
    public static LoyaltyEntryDto From(CustomerLoyaltyEntry entry) =>
        new(entry.Id, entry.Type.ToString().ToUpperInvariant(), entry.Points, entry.BalanceAfter, entry.SaleId, entry.Note, entry.CreatedAt, entry.CreatedBy);
}

/// <summary>The loyalty account of a customer.</summary>
/// <param name="Enabled">Whether the program is on.</param>
/// <param name="Balance">The points of the customer (negative after the void of a sale whose points were spent).</param>
/// <param name="PointValue">What a point is worth when redeemed.</param>
/// <param name="BalanceValue">What the balance is worth in money.</param>
/// <param name="MinPointsToRedeem">The fewest points that can be redeemed.</param>
/// <param name="Entries">A page of the ledger, newest first.</param>
/// <param name="NextCursor">The cursor of the next page.</param>
public sealed record LoyaltyAccountDto(
    bool Enabled,
    int Balance,
    [property: MoneyString] decimal PointValue,
    [property: MoneyString] decimal BalanceValue,
    int MinPointsToRedeem,
    IReadOnlyList<LoyaltyEntryDto> Entries,
    string? NextCursor);

/// <summary>The result of an adjustment.</summary>
/// <param name="Entry">The ledger line that was written.</param>
/// <param name="Balance">The points the customer has now.</param>
public sealed record LoyaltyMovementDto(LoyaltyEntryDto Entry, int Balance);

/// <summary>The loyalty settings.</summary>
/// <param name="Enabled">Whether the program is on.</param>
/// <param name="AmountPerPoint">How much of the total paid earns one point.</param>
/// <param name="PointValue">What a point is worth when redeemed.</param>
/// <param name="MinPointsToRedeem">The fewest points that can be redeemed.</param>
/// <param name="Stored">Whether the settings were ever saved (otherwise the defaults).</param>
public sealed record LoyaltySettingsDto(bool Enabled, [property: MoneyString] decimal AmountPerPoint, [property: MoneyString] decimal PointValue, int MinPointsToRedeem, bool Stored)
{
    /// <summary>Projects the settings.</summary>
    /// <param name="settings">The settings.</param>
    /// <param name="stored">Whether the row exists.</param>
    /// <returns>The DTO.</returns>
    public static LoyaltySettingsDto From(LoyaltySettings settings, bool stored) => new(settings.Enabled, settings.AmountPerPoint, settings.PointValue, settings.MinPointsToRedeem, stored);
}
