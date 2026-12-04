// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Contracts.Events;

/// <summary>A coupon was created (CLI-03).</summary>
/// <param name="CouponId">The coupon.</param>
/// <param name="Code">The code.</param>
/// <param name="Type">PERCENT or AMOUNT.</param>
/// <param name="Value">The percentage or the amount.</param>
[IntegrationEventType("coupon.created")]
public sealed record CouponCreated(Guid CouponId, string Code, string Type, [property: MoneyString] decimal Value) : IIntegrationEvent;

/// <summary>A coupon was changed (CLI-03); <paramref name="ChangedFields"/> lists the wire names of the fields that changed.</summary>
/// <param name="CouponId">The coupon.</param>
/// <param name="Code">The code after the change.</param>
/// <param name="ChangedFields">The fields that changed.</param>
[IntegrationEventType("coupon.updated")]
public sealed record CouponUpdated(Guid CouponId, string Code, IReadOnlyList<string> ChangedFields) : IIntegrationEvent;

/// <summary>A completed sale used a coupon (CLI-03 RN-6).</summary>
/// <param name="CouponId">The coupon.</param>
/// <param name="Code">The code.</param>
/// <param name="SaleId">The sale.</param>
/// <param name="CustomerId">The customer of the sale.</param>
/// <param name="Amount">The discount the coupon gave.</param>
[IntegrationEventType("coupon.redeemed")]
public sealed record CouponRedeemed(Guid CouponId, string Code, Guid SaleId, Guid CustomerId, [property: MoneyString] decimal Amount) : IIntegrationEvent;
