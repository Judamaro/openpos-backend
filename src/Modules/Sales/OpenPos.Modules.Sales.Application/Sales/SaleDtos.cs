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
    IReadOnlyList<SaleLineTaxDto> Taxes);

/// <summary>Response model: document discount.</summary>
/// <param name="Type">The type.</param>
/// <param name="Value">The value.</param>
/// <param name="Amount">The amount.</param>
/// <param name="ReasonCode">The reason code.</param>
/// <param name="AuthorizedBy">The authorized by.</param>
public sealed record DocumentDiscountDto(
    DiscountKind Type,
    [property: MoneyString] decimal Value,
    [property: MoneyString] decimal Amount,
    string? ReasonCode,
    Guid? AuthorizedBy);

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
/// <param name="ClientCreatedAt">The client created at.</param>
/// <param name="IssuedAt">The issued at.</param>
/// <param name="CreatedAt">The created at.</param>
/// <param name="CompletedAt">The completed at.</param>
/// <param name="EngineVersion">The engine version.</param>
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
    DateTimeOffset? ClientCreatedAt,
    DateTimeOffset IssuedAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset? CompletedAt,
    int EngineVersion,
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
            ? new DocumentDiscountDto(kind, value, sale.DocDiscountAmount, sale.DocDiscountReason, sale.DocDiscountAuthorizedBy)
            : null,
        [.. sale.Lines.OrderBy(line => line.LineNo).Select(ToDto)],
        [.. sale.TaxBreakdown.Select(entry => new TaxBreakdownDto(entry.Name, entry.Type, entry.Rate, entry.FiscalCode, entry.TaxableBase, entry.TaxAmount))],
        sale.Note,
        sale.OfflineOrigin,
        sale.ClientCreatedAt,
        sale.IssuedAt,
        sale.CreatedAt,
        sale.CompletedAt,
        sale.EngineVersion,
        sale.Version);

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
        [.. line.Taxes.OrderBy(tax => tax.Sequence).Select(tax => new SaleLineTaxDto(tax.TaxRateId, tax.Name, tax.Type, tax.Rate, tax.IsCompound, tax.FiscalCode, tax.Base, tax.Amount))]);
}
