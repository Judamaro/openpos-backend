// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Marketing;

/// <summary>GET /coupons (<c>marketing.coupons.manage</c>).</summary>
/// <param name="Status">ACTIVE or ARCHIVED to filter; all when <c>null</c>.</param>
public sealed record ListCouponsQuery(string? Status) : IQuery<IReadOnlyList<CouponDto>>;

/// <summary>GET /coupons/{id}.</summary>
/// <param name="Id">The coupon.</param>
public sealed record GetCouponQuery(Guid Id) : IQuery<CouponDto>;

/// <summary>POST /coupons (CLI-03 RN-5).</summary>
/// <param name="Id">A client-chosen id, optional.</param>
/// <param name="Code">The code.</param>
/// <param name="Type">PERCENT or AMOUNT.</param>
/// <param name="Value">The percentage or the amount.</param>
/// <param name="MinPurchase">The minimum purchase.</param>
/// <param name="ValidFrom">When it starts; now when omitted.</param>
/// <param name="ValidTo">When it expires.</param>
/// <param name="MaxUses">The total uses.</param>
/// <param name="MaxUsesPerCustomer">The uses per customer.</param>
public sealed record CreateCouponCommand(
    Guid? Id,
    string? Code,
    CouponType Type,
    decimal Value,
    decimal? MinPurchase,
    DateTimeOffset? ValidFrom,
    DateTimeOffset? ValidTo,
    int? MaxUses,
    int? MaxUsesPerCustomer) : ICommand<CouponDto>;

/// <summary>PATCH /coupons/{id} (If-Match).</summary>
/// <param name="Id">The coupon.</param>
/// <param name="ExpectedVersion">The version the client saw.</param>
/// <param name="Patch">What changes.</param>
public sealed record UpdateCouponCommand(Guid Id, int ExpectedVersion, CouponPatch Patch) : ICommand<CouponDto>;

/// <summary>DELETE /coupons/{id}: only a coupon that was never used; otherwise archive it.</summary>
/// <param name="Id">The coupon.</param>
public sealed record DeleteCouponCommand(Guid Id) : ICommand;

/// <summary>A coupon as the API shows it.</summary>
/// <param name="Id">The coupon.</param>
/// <param name="Code">The code.</param>
/// <param name="Type">PERCENT or AMOUNT.</param>
/// <param name="Value">The percentage or the amount.</param>
/// <param name="MinPurchase">The minimum purchase.</param>
/// <param name="ValidFrom">When it starts.</param>
/// <param name="ValidTo">When it expires.</param>
/// <param name="MaxUses">The total uses.</param>
/// <param name="MaxUsesPerCustomer">The uses per customer.</param>
/// <param name="Status">ACTIVE or ARCHIVED.</param>
/// <param name="Uses">How many times it was used (voided sales excluded).</param>
/// <param name="Version">The version (ETag).</param>
public sealed record CouponDto(
    Guid Id,
    string Code,
    string Type,
    [property: MoneyString] decimal Value,
    [property: MoneyString] decimal? MinPurchase,
    DateTimeOffset ValidFrom,
    DateTimeOffset? ValidTo,
    int? MaxUses,
    int? MaxUsesPerCustomer,
    string Status,
    int Uses,
    int Version) : IVersioned
{
    /// <summary>Projects a coupon.</summary>
    /// <param name="coupon">The coupon.</param>
    /// <param name="uses">How many times it was used.</param>
    /// <returns>The DTO.</returns>
    public static CouponDto From(Coupon coupon, int uses) =>
        new(
            coupon.Id,
            coupon.Code,
            coupon.Type.ToString().ToUpperInvariant(),
            coupon.Value,
            coupon.MinPurchase,
            coupon.ValidFrom,
            coupon.ValidTo,
            coupon.MaxUses,
            coupon.MaxUsesPerCustomer,
            coupon.Status.ToString().ToUpperInvariant(),
            uses,
            coupon.Version);
}

/// <summary>PUT /sales/{id}/coupon: applies a coupon to the DRAFT as its document discount (CLI-03 RN-6).</summary>
/// <param name="SaleId">The sale.</param>
/// <param name="ExpectedVersion">The version the client saw.</param>
/// <param name="Code">The code of the coupon.</param>
public sealed record SetSaleCouponCommand(Guid SaleId, int ExpectedVersion, string? Code) : ICommand<SaleDto>;

/// <summary>DELETE /sales/{id}/coupon.</summary>
/// <param name="SaleId">The sale.</param>
/// <param name="ExpectedVersion">The version the client saw.</param>
public sealed record ClearSaleCouponCommand(Guid SaleId, int ExpectedVersion) : ICommand<SaleDto>;

/// <summary>PUT /sales/{id}/loyalty: redeems loyalty points of the customer as the document discount of the DRAFT (CLI-03 RN-3).</summary>
/// <param name="SaleId">The sale.</param>
/// <param name="ExpectedVersion">The version the client saw.</param>
/// <param name="Points">The points to redeem.</param>
public sealed record SetSaleLoyaltyCommand(Guid SaleId, int ExpectedVersion, int Points) : ICommand<SaleDto>;

/// <summary>DELETE /sales/{id}/loyalty.</summary>
/// <param name="SaleId">The sale.</param>
/// <param name="ExpectedVersion">The version the client saw.</param>
public sealed record ClearSaleLoyaltyCommand(Guid SaleId, int ExpectedVersion) : ICommand<SaleDto>;
