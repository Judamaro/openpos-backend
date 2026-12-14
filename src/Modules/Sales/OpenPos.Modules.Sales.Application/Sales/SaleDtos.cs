// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Sales;

/// <summary>Response model: sale customer.</summary>
/// <param name="Id">The id.</param>
/// <param name="DisplayName">The display name.</param>
/// <param name="DocumentType">The document type.</param>
/// <param name="DocumentNumber">The document number.</param>
/// <param name="IsSystem">Whether it is system.</param>
public sealed record SaleCustomerDto(Guid Id, string DisplayName, string? DocumentType, string? DocumentNumber, bool IsSystem);

/// <summary>Response model: sale line tax.</summary>
/// <param name="TaxRateId">The tax rate identifier.</param>
/// <param name="Name">The name.</param>
/// <param name="Type">The type.</param>
/// <param name="Rate">The rate.</param>
/// <param name="IsCompound">Whether it is compound.</param>
/// <param name="FiscalCode">The fiscal code.</param>
/// <param name="Base">The base.</param>
/// <param name="Amount">The amount.</param>
public sealed record SaleLineTaxDto(
    Guid TaxRateId,
    string Name,
    TaxRateType Type,
    [property: RateString] decimal Rate,
    bool IsCompound,
    string? FiscalCode,
    [property: MoneyString] decimal Base,
    [property: MoneyString] decimal Amount);

/// <summary>Response model: line discount.</summary>
/// <param name="Type">The type.</param>
/// <param name="Value">The value.</param>
/// <param name="Amount">The amount.</param>
/// <param name="ReasonCode">The reason code.</param>
/// <param name="AuthorizedBy">The authorized by.</param>
public sealed record LineDiscountDto(
    DiscountKind Type,
    [property: MoneyString] decimal Value,
    [property: MoneyString] decimal Amount,
    string? ReasonCode,
    Guid? AuthorizedBy);

/// <summary>Response model: sale line.</summary>
/// <param name="Id">The id.</param>
/// <param name="LineNo">The line no.</param>
/// <param name="VariantId">The variant identifier.</param>
/// <param name="Sku">The sku.</param>
/// <param name="Name">The name.</param>
/// <param name="SellBy">The sell by.</param>
/// <param name="Uom">The uom.</param>
/// <param name="Quantity">The quantity.</param>
/// <param name="UnitPrice">The unit price.</param>
/// <param name="UnitPriceOverridden">The unit price overridden.</param>
/// <param name="NoDiscount">The no discount.</param>
/// <param name="Discount">The discount.</param>
/// <param name="DocumentDiscountShare">The document discount share.</param>
/// <param name="GrossAmount">The gross amount.</param>
/// <param name="NetAmount">The net amount.</param>
/// <param name="TaxAmount">The tax amount.</param>
/// <param name="Total">The total.</param>
/// <param name="Note">The note.</param>
/// <param name="Taxes">The taxes.</param>
/// <param name="ParentLineId">The line a modifier sub-line belongs to, or null for a regular line (CAT-05).</param>
/// <param name="IsModifier">Whether the line is a modifier sub-line: it follows its parent and cannot be changed on its own.</param>
/// <param name="ModifierOptionId">The catalog option the sub-line was created from, or null.</param>
public sealed record SaleLineDto(
    Guid Id,
    int LineNo,
    Guid VariantId,
    string Sku,
    string Name,
    SellBy SellBy,
    string? Uom,
    [property: QuantityString] decimal Quantity,
    [property: MoneyString] decimal UnitPrice,
    bool UnitPriceOverridden,
    bool NoDiscount,
    LineDiscountDto? Discount,
    [property: MoneyString] decimal DocumentDiscountShare,
    [property: MoneyString] decimal GrossAmount,
    [property: MoneyString] decimal NetAmount,
    [property: MoneyString] decimal TaxAmount,
    [property: MoneyString] decimal Total,
    string? Note,
    IReadOnlyList<SaleLineTaxDto> Taxes,
    Guid? ParentLineId,
    bool IsModifier,
    Guid? ModifierOptionId);

/// <summary>Response model: document discount.</summary>
/// <param name="Type">The type.</param>
/// <param name="Value">The value.</param>
/// <param name="Amount">The amount.</param>
/// <param name="ReasonCode">The reason code.</param>
/// <param name="AuthorizedBy">The authorized by.</param>
/// <param name="Source">MANUAL, LOYALTY or COUPON (CLI-03 RN-7): there is one document discount per sale.</param>
/// <param name="LoyaltyPoints">The points a LOYALTY discount redeems.</param>
/// <param name="CouponId">The coupon of a COUPON discount.</param>
/// <param name="CouponCode">The code of the coupon of a COUPON discount.</param>
public sealed record DocumentDiscountDto(
    DiscountKind Type,
    [property: MoneyString] decimal Value,
    [property: MoneyString] decimal Amount,
    string? ReasonCode,
    Guid? AuthorizedBy,
    string Source = "MANUAL",
    int? LoyaltyPoints = null,
    Guid? CouponId = null,
    string? CouponCode = null);

/// <summary>Response model: tax breakdown.</summary>
/// <param name="Name">The name.</param>
/// <param name="Type">The type.</param>
/// <param name="Rate">The rate.</param>
/// <param name="FiscalCode">The fiscal code.</param>
/// <param name="TaxableBase">The taxable base.</param>
/// <param name="TaxAmount">The tax amount.</param>
public sealed record TaxBreakdownDto(
    string Name,
    TaxRateType Type,
    [property: RateString] decimal Rate,
    string? FiscalCode,
    [property: MoneyString] decimal TaxableBase,
    [property: MoneyString] decimal TaxAmount);

/// <summary>The sale with its lines and totals (POS-01 RN-8): every response of a mutation is this document, with the new <c>version</c> (and <c>ETag</c>).</summary>
/// <param name="Id">The id.</param>
/// <param name="BranchId">The branch identifier.</param>
/// <param name="RegisterId">The register identifier.</param>
/// <param name="TerminalId">The terminal identifier.</param>
/// <param name="CashSessionId">The cash session identifier.</param>
/// <param name="CashierId">The cashier identifier.</param>
/// <param name="Customer">The customer.</param>
/// <param name="Status">The status.</param>
/// <param name="TicketNumber">The ticket number.</param>
/// <param name="Currency">The currency.</param>
/// <param name="PricesIncludeTax">The prices include tax.</param>
/// <param name="Subtotal">The subtotal.</param>
/// <param name="DiscountTotal">The discount total.</param>
/// <param name="TaxTotal">The tax total.</param>
/// <param name="Total">The total.</param>
/// <param name="RoundingAdjustment">The rounding adjustment.</param>
/// <param name="PaidTotal">The paid total.</param>
/// <param name="ChangeTotal">The change total.</param>
/// <param name="DocumentDiscount">The document discount.</param>
/// <param name="Lines">The lines.</param>
/// <param name="TaxBreakdown">The tax breakdown.</param>
/// <param name="Note">The note.</param>
/// <param name="OfflineOrigin">The offline origin.</param>
/// <param name="SyncApplied">Whether the sale was applied by the sync push of a terminal (its cashier is then the operator the terminal claimed).</param>
/// <param name="ClientCreatedAt">The client created at.</param>
/// <param name="IssuedAt">The issued at.</param>
/// <param name="CreatedAt">The created at.</param>
/// <param name="CompletedAt">The completed at.</param>
/// <param name="EngineVersion">The engine version.</param>
/// <param name="Payments">The payments (PAG-01), empty until the sale completes.</param>
/// <param name="ReceiptUrl">The URL of the receipt of a completed or voided sale.</param>
/// <param name="PrintStatus">NONE, PRINTED or FAILED as the client reported (TIC-01).</param>
/// <param name="ReprintCount">How many reprints the sale has (TIC-03).</param>
/// <param name="VoidedAt">When the sale was voided.</param>
/// <param name="VoidReason">The void reason code.</param>
/// <param name="VoidNote">The void note.</param>
/// <param name="VoidedBy">Who voided the sale.</param>
/// <param name="AuthorizedBy">The supervisor of the void override.</param>
/// <param name="ParkedAt">When the sale was parked (POS-02); kept after it is resumed.</param>
/// <param name="ParkedBy">Who parked it.</param>
/// <param name="ParkedLabel">The label of the parked sale.</param>
/// <param name="SplitFromId">The sale this one was split from (POS-05).</param>
/// <param name="SplitInto">The children of a SPLIT sale.</param>
/// <param name="LayawayExpiresAt">When the layaway expires (PAG-03); null for a sale that is not a layaway.</param>
/// <param name="LayawayBalance">What a PARTIALLY_PAID sale still has to receive; null otherwise.</param>
/// <param name="CancelledAt">When the layaway was cancelled.</param>
/// <param name="CancelReason">Why the layaway was cancelled.</param>
/// <param name="CancelledBy">Who cancelled the layaway.</param>
/// <param name="Version">The version.</param>
public sealed record SaleDto(
    Guid Id,
    Guid BranchId,
    Guid RegisterId,
    Guid TerminalId,
    Guid CashSessionId,
    Guid CashierId,
    SaleCustomerDto? Customer,
    SaleStatus Status,
    string? TicketNumber,
    string Currency,
    bool PricesIncludeTax,
    [property: MoneyString] decimal Subtotal,
    [property: MoneyString] decimal DiscountTotal,
    [property: MoneyString] decimal TaxTotal,
    [property: MoneyString] decimal Total,
    [property: MoneyString] decimal RoundingAdjustment,
    [property: MoneyString] decimal PaidTotal,
    [property: MoneyString] decimal ChangeTotal,
    DocumentDiscountDto? DocumentDiscount,
    IReadOnlyList<SaleLineDto> Lines,
    IReadOnlyList<TaxBreakdownDto> TaxBreakdown,
    string? Note,
    bool OfflineOrigin,
    bool SyncApplied,
    DateTimeOffset? ClientCreatedAt,
    DateTimeOffset IssuedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset? CompletedAt,
    int EngineVersion,
    IReadOnlyList<SalePaymentDto> Payments,
    string? ReceiptUrl,
    string PrintStatus,
    int ReprintCount,
    DateTimeOffset? VoidedAt,
    string? VoidReason,
    string? VoidNote,
    Guid? VoidedBy,
    Guid? AuthorizedBy,
    DateTimeOffset? ParkedAt,
    Guid? ParkedBy,
    string? ParkedLabel,
    Guid? SplitFromId,
    IReadOnlyList<Guid> SplitInto,
    DateTimeOffset? LayawayExpiresAt,
    [property: MoneyString] decimal? LayawayBalance,
    DateTimeOffset? CancelledAt,
    string? CancelReason,
    Guid? CancelledBy,
    int Version) : IVersioned;

/// <summary>Response model: discount reason.</summary>
/// <param name="Code">The code.</param>
/// <param name="Name">The name.</param>
/// <param name="IsActive">Whether it is active.</param>
public sealed record DiscountReasonDto(string Code, string Name, bool IsActive);

/// <summary>The sale dto mapper.</summary>
internal static class SaleDtoMapper
{
    public static SaleDto ToDto(Sale sale, SaleCustomerDto? customer) => new(
        sale.Id,
        sale.BranchId,
        sale.RegisterId,
        sale.TerminalId,
        sale.CashSessionId,
        sale.CashierId,
        customer,
        sale.Status,
        sale.TicketNumber,
        sale.Currency,
        sale.PricesIncludeTaxSnapshot,
        sale.Subtotal,
        sale.DiscountTotal,
        sale.TaxTotal,
        sale.Total,
        sale.RoundingAdjustment,
        sale.PaidTotal,
        sale.ChangeTotal,
        sale.DocDiscountType is { } kind && sale.DocDiscountValue is { } value
            ? new DocumentDiscountDto(kind, value, sale.DocDiscountAmount, sale.DocDiscountReason, sale.DocDiscountAuthorizedBy, sale.DocDiscountSource.ToString().ToUpperInvariant(), sale.DocDiscountPoints, sale.DocDiscountCouponId, sale.DocDiscountCouponCode)
            : null,
        [.. sale.Lines.OrderBy(line => line.LineNo).Select(ToDto)],
        [.. sale.TaxBreakdown.Select(entry => new TaxBreakdownDto(entry.Name, entry.Type, entry.Rate, entry.FiscalCode, entry.TaxableBase, entry.TaxAmount))],
        sale.Note,
        sale.OfflineOrigin,
        sale.SyncApplied,
        sale.ClientCreatedAt,
        sale.IssuedAt,
        sale.CreatedAt,
        sale.CompletedAt,
        sale.EngineVersion,
        [.. sale.Payments.OrderBy(payment => payment.Position).Select(ToDto)],
        sale.Status is SaleStatus.Completed or SaleStatus.Voided or SaleStatus.PartiallyPaid ? $"/api/v1/sales/{sale.Id}/receipt" : null,
        sale.PrintStatus,
        sale.ReprintCount,
        sale.VoidedAt,
        sale.VoidReason,
        sale.VoidNote,
        sale.VoidedBy,
        sale.AuthorizedBy,
        sale.ParkedAt,
        sale.ParkedBy,
        sale.ParkedLabel,
        sale.SplitFromId,
        sale.SplitInto,
        sale.LayawayExpiresAt,
        sale.Status == SaleStatus.PartiallyPaid ? sale.LayawayBalance : null,
        sale.CancelledAt,
        sale.CancelReason,
        sale.CancelledBy,
        sale.Version);

    private static SalePaymentDto ToDto(Payment payment) => new(
        payment.Id,
        payment.MethodId,
        payment.MethodCode,
        payment.MethodName,
        payment.Kind,
        payment.Amount,
        payment.TenderedAmount,
        payment.ChangeAmount,
        payment.Reference,
        payment.ProofAssetId,
        payment.Status,
        payment.OpensDrawer,
        payment.CardBrand,
        payment.Last4);

    private static SaleLineDto ToDto(SaleLine line) => new(
        line.Id,
        line.LineNo,
        line.VariantId,
        line.Sku,
        line.Name,
        line.SellBy,
        line.Uom,
        line.Quantity,
        line.UnitPrice,
        line.UnitPriceOverridden,
        line.NoDiscount,
        line.DiscountType is { } kind && line.DiscountValue is { } value
            ? new LineDiscountDto(kind, value, line.DiscountAmount, line.DiscountReasonCode, line.DiscountAuthorizedBy)
            : null,
        line.DocumentDiscountShare,
        line.GrossAmount,
        line.NetAmount,
        line.TaxAmount,
        line.Total,
        line.Note,
        [.. line.Taxes.OrderBy(tax => tax.Sequence).Select(tax => new SaleLineTaxDto(tax.TaxRateId, tax.Name, tax.Type, tax.Rate, tax.IsCompound, tax.FiscalCode, tax.Base, tax.Amount))],
        line.ParentLineId,
        line.IsModifier,
        line.ModifierOptionId);
}
