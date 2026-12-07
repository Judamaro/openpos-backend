// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain;

/// <summary>A modifier sub-line of an offline sale, with the amounts the terminal charged.</summary>
/// <param name="Id">The id the client gave the sub-line, or null to generate one.</param>
/// <param name="Modifier">The option, its name and the price it adds per unit.</param>
/// <param name="Figures">The amounts of the sub-line.</param>
public sealed record OfflineModifierData(Guid? Id, ModifierSpec Modifier, PricedLine Figures);

/// <summary>A line of an offline sale, with the amounts the terminal charged and its modifier sub-lines.</summary>
/// <param name="Id">The id the client gave the line.</param>
/// <param name="Spec">What the catalog says about the variant, with the unit price the terminal charged and the tax rules it applied.</param>
/// <param name="Quantity">The quantity.</param>
/// <param name="Discount">The line discount the cashier gave, or null.</param>
/// <param name="DiscountReasonCode">The reason of the discount.</param>
/// <param name="Note">The note of the line.</param>
/// <param name="Figures">The amounts of the line.</param>
/// <param name="Modifiers">The modifier sub-lines.</param>
public sealed record OfflineLineData(
    Guid Id,
    LineSpec Spec,
    decimal Quantity,
    DiscountInput? Discount,
    string? DiscountReasonCode,
    string? Note,
    PricedLine Figures,
    IReadOnlyList<OfflineModifierData> Modifiers);

/// <summary>The document discount of an offline sale.</summary>
/// <param name="Input">The type and value of the discount.</param>
/// <param name="Source">Where it comes from: manual or a coupon (points cannot be redeemed offline).</param>
/// <param name="ReasonCode">The reason of a manual discount.</param>
/// <param name="CouponId">The coupon, when it comes from one the server knows.</param>
/// <param name="CouponCode">The code of the coupon.</param>
public sealed record OfflineDocumentDiscount(DiscountInput Input, DocDiscountSource Source, string? ReasonCode, Guid? CouponId, string? CouponCode);

/// <summary>
/// A sale that a terminal completed offline, as the terminal charged and printed it (ADR 0017, decision 2): the amounts are the client's, the server only
/// checked them. It becomes a COMPLETED sale in one step.
/// </summary>
/// <param name="Header">Where and by whom the sale was made, with the business settings it was priced with.</param>
/// <param name="IssuedAt">When the sale was made, corrected by the clock skew of the terminal.</param>
/// <param name="CompletedAt">When the server applied it.</param>
/// <param name="TicketNumber">The ticket number of the register.</param>
/// <param name="ProvisionalTicketNumber">The provisional number the terminal printed when the ticket did not come from a block, or null.</param>
/// <param name="CatalogSnapshotVersion">The catalog version the terminal sold from.</param>
/// <param name="LateSync">Whether the cash session was already closed.</param>
/// <param name="ClockSkewMs">The clock skew the issue instant was corrected by, or null when it was not corrected.</param>
/// <param name="Lines">The lines.</param>
/// <param name="DocumentDiscount">The document discount, or null.</param>
/// <param name="Subtotal">The subtotal.</param>
/// <param name="DiscountTotal">The discount total.</param>
/// <param name="TaxTotal">The tax total.</param>
/// <param name="Total">The total.</param>
/// <param name="RoundingAdjustment">The cash rounding adjustment.</param>
/// <param name="Note">The note.</param>
/// <param name="Payments">The payments.</param>
public sealed record OfflineSaleData(
    NewSale Header,
    DateTimeOffset IssuedAt,
    DateTimeOffset CompletedAt,
    string TicketNumber,
    string? ProvisionalTicketNumber,
    string? CatalogSnapshotVersion,
    bool LateSync,
    long? ClockSkewMs,
    IReadOnlyList<OfflineLineData> Lines,
    OfflineDocumentDiscount? DocumentDiscount,
    decimal Subtotal,
    decimal DiscountTotal,
    decimal TaxTotal,
    decimal Total,
    decimal RoundingAdjustment,
    string? Note,
    IReadOnlyList<PlannedPayment> Payments);
