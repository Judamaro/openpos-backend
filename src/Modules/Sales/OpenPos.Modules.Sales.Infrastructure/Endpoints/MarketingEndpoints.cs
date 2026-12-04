// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Endpoints;

/// <summary>Request body: create a coupon.</summary>
/// <param name="Id">A client-chosen id, optional.</param>
/// <param name="Code">The code: 4 to 30 characters of A-Z, 0-9 and -, unique ignoring case.</param>
/// <param name="Type">PERCENT or AMOUNT.</param>
/// <param name="Value">The percentage (0 to 100) or the amount.</param>
/// <param name="MinPurchase">The minimum purchase.</param>
/// <param name="ValidFrom">When it starts; now when omitted.</param>
/// <param name="ValidTo">When it expires.</param>
/// <param name="MaxUses">The total uses.</param>
/// <param name="MaxUsesPerCustomer">The uses per customer (it then needs a customer).</param>
public sealed record CreateCouponRequest(
    Guid? Id,
    string? Code,
    CouponType? Type,
    [property: MoneyString] decimal? Value,
    [property: MoneyString] decimal? MinPurchase,
    DateTimeOffset? ValidFrom,
    DateTimeOffset? ValidTo,
    int? MaxUses,
    int? MaxUsesPerCustomer);

/// <summary>Request body: update a coupon; a field that is not sent stays, a nullable one sent as <c>null</c> is cleared (send <c>min_purchase</c> as a JSON number).</summary>
/// <param name="Code">The new code.</param>
/// <param name="Type">The new type.</param>
/// <param name="Value">The new value (a JSON number).</param>
/// <param name="MinPurchase">The new minimum purchase.</param>
/// <param name="ValidFrom">The new start.</param>
/// <param name="ValidTo">The new expiry.</param>
/// <param name="MaxUses">The new total uses.</param>
/// <param name="MaxUsesPerCustomer">The new uses per customer.</param>
/// <param name="Status">ACTIVE or ARCHIVED.</param>
public sealed record UpdateCouponRequest(
    string? Code,
    CouponType? Type,
    decimal? Value,
    Patchable<decimal?> MinPurchase,
    DateTimeOffset? ValidFrom,
    Patchable<DateTimeOffset?> ValidTo,
    Patchable<int?> MaxUses,
    Patchable<int?> MaxUsesPerCustomer,
    CouponStatus? Status);

/// <summary>Request body: apply a coupon.</summary>
/// <param name="Code">The code.</param>
public sealed record ApplyCouponRequest(string? Code);

/// <summary>Request body: redeem loyalty points.</summary>
/// <param name="Points">The points to redeem.</param>
public sealed record RedeemPointsRequest(int? Points);

/// <summary>Minimal API endpoints of the coupons and of the coupon and loyalty discounts of a sale (CLI-03).</summary>
internal static class MarketingEndpoints
{
    public static void MapMarketingEndpoints(this IEndpointRouteBuilder endpoints)
    {
        MapCoupons(endpoints);
        MapSaleDiscounts(endpoints);
    }

    private static void MapCoupons(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/coupons").WithTags("Coupons");

        group.MapGet("/", async (string? status, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListCouponsQuery(status), ct)).ToHttpResult(list => Results.Ok(new { data = list, next_cursor = (string?)null })))
            .WithSummary("The coupons by code, with the uses of each (voided sales excluded); status=ACTIVE|ARCHIVED filters")
            .RequirePermission(PermissionCodes.MarketingCouponsManage);

        group.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetCouponQuery(id), ct)).ToHttpResult())
            .WithSummary("A coupon")
            .RequirePermission(PermissionCodes.MarketingCouponsManage);

        group.MapPost("/", async (CreateCouponRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                body.Type is null ? SaleErrors.Required("type", "is required (PERCENT or AMOUNT)").ToProblem()
                : body.Value is null ? SaleErrors.Required("value").ToProblem()
                : (await dispatcher.Send(
                    new CreateCouponCommand(body.Id, body.Code, body.Type.Value, body.Value.Value, body.MinPurchase, body.ValidFrom, body.ValidTo, body.MaxUses, body.MaxUsesPerCustomer),
                    ct)).ToCreatedResult(coupon => $"/api/v1/coupons/{coupon.Id}"))
            .WithSummary("Creates a coupon: code (4 to 30 of A-Z, 0-9, -; unique ignoring case), type PERCENT (0 to 100) or AMOUNT, value, min_purchase, valid_from (default now), valid_to, max_uses, max_uses_per_customer (needs a customer). Audited; event coupon.created")
            .RequirePermission(PermissionCodes.MarketingCouponsManage);

        group.MapPatch("/{id:guid}", async (Guid id, UpdateCouponRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new UpdateCouponCommand(id, version.Value, new CouponPatch(body.Code, body.Type, body.Value, body.MinPurchase, body.ValidFrom, body.ValidTo, body.MaxUses, body.MaxUsesPerCustomer, body.Status)),
                    ct)).ToHttpResult())
            .WithSummary("Updates a coupon, or archives it with status=ARCHIVED; requires If-Match. Audited; event coupon.updated")
            .RequirePermission(PermissionCodes.MarketingCouponsManage)
            .WithIfMatch();

        group.MapDelete("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DeleteCouponCommand(id), ct)).ToHttpResult())
            .WithSummary("Deletes a coupon that no sale ever used (INVALID_STATE otherwise: archive it)")
            .RequirePermission(PermissionCodes.MarketingCouponsManage);
    }

    private static void MapSaleDiscounts(IEndpointRouteBuilder endpoints)
    {
        var sales = endpoints.MapGroup("/sales/{id:guid}").WithTags("Sales");

        sales.MapPut("/coupon", async (Guid id, ApplyCouponRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SetSaleCouponCommand(id, version.Value, body.Code), ct)).ToHttpResult())
            .WithSummary("Applies a coupon to the DRAFT as its document discount (source COUPON; no role limit, no reason; lines with no_discount excluded). COUPON_INVALID (reason NOT_FOUND, INACTIVE, NOT_STARTED, EXPIRED, MIN_PURCHASE, EXHAUSTED, CUSTOMER_REQUIRED, CUSTOMER_EXHAUSTED), DOCUMENT_DISCOUNT_TAKEN. The use is consumed and checked again when the sale completes; requires If-Match")
            .WithErrorCodes(ErrorCodes.CouponInvalid, ErrorCodes.DocumentDiscountTaken, ErrorCodes.SaleNotEditable)
            .RequirePermission(PermissionCodes.SalesDiscountApply)
            .WithIfMatch();

        sales.MapDelete("/coupon", async (Guid id, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ClearSaleCouponCommand(id, version.Value), ct)).ToHttpResult())
            .WithSummary("Removes the coupon discount; requires If-Match")
            .RequirePermission(PermissionCodes.SalesDiscountApply)
            .WithIfMatch();

        sales.MapPut("/loyalty", async (Guid id, RedeemPointsRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                body.Points is null
                    ? SaleErrors.Required("points").ToProblem()
                    : (await dispatcher.Send(new SetSaleLoyaltyCommand(id, version.Value, body.Points.Value), ct)).ToHttpResult())
            .WithSummary("Redeems loyalty points of the customer of the DRAFT as its document discount of points x point_value (source LOYALTY; no role limit, no reason). INSUFFICIENT_POINTS, LOYALTY_DISABLED, CUSTOMER_REQUIRED, DOCUMENT_DISCOUNT_TAKEN, DISCOUNT_EXCEEDS_AMOUNT. The balance is checked again when the sale completes; requires If-Match")
            .WithErrorCodes(ErrorCodes.InsufficientPoints, ErrorCodes.LoyaltyDisabled, ErrorCodes.CustomerRequired, ErrorCodes.DocumentDiscountTaken, ErrorCodes.SaleNotEditable)
            .RequirePermission(PermissionCodes.SalesDiscountApply)
            .WithIfMatch();

        sales.MapDelete("/loyalty", async (Guid id, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ClearSaleLoyaltyCommand(id, version.Value), ct)).ToHttpResult())
            .WithSummary("Removes the loyalty discount; requires If-Match")
            .RequirePermission(PermissionCodes.SalesDiscountApply)
            .WithIfMatch();
    }
}
