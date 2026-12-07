// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Contracts;

/// <summary>A tax of an offline sale line, as the terminal applied it.</summary>
/// <param name="TaxRateId">The tax rate of the catalog.</param>
/// <param name="Name">The name of the tax.</param>
/// <param name="Type">The kind of tax: <c>PERCENT</c> or <c>FIXED_PER_UNIT</c>.</param>
/// <param name="Rate">The rate (percent units) or the amount per unit.</param>
/// <param name="IsCompound">Whether the tax is computed over the previous taxes.</param>
/// <param name="FiscalCode">The fiscal code of the tax, if any.</param>
/// <param name="Base">The amount the tax was computed on.</param>
/// <param name="Amount">The tax.</param>
public sealed record OfflineSaleTax(
    Guid TaxRateId,
    string Name,
    string Type,
    [property: RateString] decimal Rate,
    bool IsCompound,
    string? FiscalCode,
    [property: MoneyString] decimal Base,
    [property: MoneyString] decimal Amount);

/// <summary>The amounts a terminal computed for a line or a modifier sub-line (POS-04).</summary>
/// <param name="GrossAmount">Unit price times quantity, rounded.</param>
/// <param name="DiscountAmount">The line discount.</param>
/// <param name="DocumentDiscountShare">The share of the document discount.</param>
/// <param name="NetAmount">The base of the line without taxes.</param>
/// <param name="TaxAmount">The sum of the taxes.</param>
/// <param name="Total">Net plus taxes.</param>
/// <param name="Taxes">The taxes, in application order.</param>
public sealed record OfflineSaleFigures(
    [property: MoneyString] decimal GrossAmount,
    [property: MoneyString] decimal DiscountAmount,
    [property: MoneyString] decimal DocumentDiscountShare,
    [property: MoneyString] decimal NetAmount,
    [property: MoneyString] decimal TaxAmount,
    [property: MoneyString] decimal Total,
    IReadOnlyList<OfflineSaleTax> Taxes);

/// <summary>A modifier the cashier added to a line; it becomes a sub-line that follows the quantity of the line (CAT-05). The amounts of the sub-line are flat, as the terminal sends them.</summary>
/// <param name="Id">The id the client gave the sub-line, or null.</param>
/// <param name="OptionId">The option of the catalog.</param>
/// <param name="Name">The name of the option.</param>
/// <param name="UnitPrice">The price it adds per unit of the line.</param>
/// <param name="GrossAmount">Unit price times quantity, rounded.</param>
/// <param name="DiscountAmount">The discount of the sub-line.</param>
/// <param name="DocumentDiscountShare">The share of the document discount.</param>
/// <param name="NetAmount">The base of the sub-line without taxes.</param>
/// <param name="TaxAmount">The sum of the taxes.</param>
/// <param name="Total">Net plus taxes.</param>
/// <param name="Taxes">The taxes, in application order.</param>
public sealed record OfflineSaleModifier(
    Guid? Id,
    Guid OptionId,
    string Name,
    [property: MoneyString] decimal UnitPrice,
    [property: MoneyString] decimal GrossAmount,
    [property: MoneyString] decimal DiscountAmount,
    [property: MoneyString] decimal DocumentDiscountShare,
    [property: MoneyString] decimal NetAmount,
    [property: MoneyString] decimal TaxAmount,
    [property: MoneyString] decimal Total,
    IReadOnlyList<OfflineSaleTax>? Taxes)
{
    /// <summary>Gets the amounts as a group.</summary>
    [JsonIgnore]
    public OfflineSaleFigures Figures => new(GrossAmount, DiscountAmount, DocumentDiscountShare, NetAmount, TaxAmount, Total, Taxes ?? []);
}

/// <summary>A line of an offline sale, with the amounts the terminal computed (POS-04) flat on the line.</summary>
/// <param name="Id">The id the client gave the line.</param>
/// <param name="VariantId">The variant sold.</param>
/// <param name="Quantity">The quantity.</param>
/// <param name="UnitPrice">The unit price the terminal charged.</param>
/// <param name="PriceOverridden">Whether the cashier changed the catalog price.</param>
/// <param name="DiscountType">The kind of the line discount, <c>PERCENT</c> or <c>AMOUNT</c>, or null.</param>
/// <param name="DiscountValue">The value of the line discount.</param>
/// <param name="DiscountReasonCode">The reason of the line discount.</param>
/// <param name="Note">The note of the line.</param>
/// <param name="GrossAmount">Unit price times quantity, rounded.</param>
/// <param name="DiscountAmount">The line discount.</param>
/// <param name="DocumentDiscountShare">The share of the document discount.</param>
/// <param name="NetAmount">The base of the line without taxes.</param>
/// <param name="TaxAmount">The sum of the taxes.</param>
/// <param name="Total">Net plus taxes.</param>
/// <param name="Taxes">The taxes, in application order.</param>
/// <param name="Modifiers">The modifiers.</param>
public sealed record OfflineSaleLine(
    Guid Id,
    Guid VariantId,
    [property: QuantityString] decimal Quantity,
    [property: MoneyString] decimal UnitPrice,
    bool PriceOverridden,
    string? DiscountType,
    [property: MoneyString] decimal? DiscountValue,
    string? DiscountReasonCode,
    string? Note,
    [property: MoneyString] decimal GrossAmount,
    [property: MoneyString] decimal DiscountAmount,
    [property: MoneyString] decimal DocumentDiscountShare,
    [property: MoneyString] decimal NetAmount,
    [property: MoneyString] decimal TaxAmount,
    [property: MoneyString] decimal Total,
    IReadOnlyList<OfflineSaleTax>? Taxes,
    IReadOnlyList<OfflineSaleModifier>? Modifiers)
{
    /// <summary>Gets the amounts as a group.</summary>
    [JsonIgnore]
    public OfflineSaleFigures Figures => new(GrossAmount, DiscountAmount, DocumentDiscountShare, NetAmount, TaxAmount, Total, Taxes ?? []);
}

/// <summary>The document discount of an offline sale.</summary>
/// <param name="Type">The kind, <c>PERCENT</c> or <c>AMOUNT</c>.</param>
/// <param name="Value">The percentage or the amount.</param>
/// <param name="ReasonCode">The reason of a manual discount.</param>
public sealed record OfflineSaleDiscount(string Type, [property: MoneyString] decimal Value, string? ReasonCode);

/// <summary>The totals of an offline sale as the terminal computed them.</summary>
/// <param name="Subtotal">The sum of the net amounts.</param>
/// <param name="DiscountTotal">Line discounts plus the document discount.</param>
/// <param name="TaxTotal">The sum of the taxes.</param>
/// <param name="Total">Subtotal plus taxes.</param>
/// <param name="RoundingAdjustment">The cash rounding of the payment (PAG-02).</param>
public sealed record OfflineSaleTotals(
    [property: MoneyString] decimal Subtotal,
    [property: MoneyString] decimal DiscountTotal,
    [property: MoneyString] decimal TaxTotal,
    [property: MoneyString] decimal Total,
    [property: MoneyString] decimal RoundingAdjustment);

/// <summary>A payment of an offline sale.</summary>
/// <param name="Id">The id the client gave the payment.</param>
/// <param name="MethodId">The payment method.</param>
/// <param name="Amount">The amount applied to the sale (for cash, net of the change).</param>
/// <param name="Tendered">What the customer handed over (cash).</param>
/// <param name="Reference">The reference of the payment.</param>
/// <param name="CardBrand">The brand of a card payment.</param>
/// <param name="Last4">The last four digits of a card payment.</param>
public sealed record OfflineSalePayment(
    Guid? Id,
    Guid MethodId,
    [property: MoneyString] decimal Amount,
    [property: MoneyString] decimal? Tendered,
    string? Reference,
    string? CardBrand,
    string? Last4);

/// <summary>The document of a sale a terminal completed while it was offline (OFF-02 RN-5).</summary>
/// <param name="Id">The id the client gave the sale.</param>
/// <param name="CashSessionId">The cash session of the sale.</param>
/// <param name="CashierId">The cashier.</param>
/// <param name="CustomerId">The customer as the client knows it; Sync resolves it through the aliases before calling the applier.</param>
/// <param name="TicketNumber">The ticket number printed: from a block, or provisional (<c>OFF-&lt;terminal&gt;-&lt;seq&gt;</c>).</param>
/// <param name="TicketBlockId">The block the ticket number comes from, or null for a provisional number.</param>
/// <param name="CatalogSnapshotVersion">The catalog version the terminal sold from.</param>
/// <param name="Lines">The lines.</param>
/// <param name="DocumentDiscount">The document discount, or null.</param>
/// <param name="CouponCode">The coupon the cashier applied, or null.</param>
/// <param name="Totals">The totals.</param>
/// <param name="Payments">The payments.</param>
/// <param name="Note">The note of the sale.</param>
public sealed record OfflineSale(
    Guid Id,
    Guid CashSessionId,
    Guid CashierId,
    Guid? CustomerId,
    string TicketNumber,
    Guid? TicketBlockId,
    string? CatalogSnapshotVersion,
    IReadOnlyList<OfflineSaleLine> Lines,
    OfflineSaleDiscount? DocumentDiscount,
    string? CouponCode,
    OfflineSaleTotals Totals,
    IReadOnlyList<OfflineSalePayment> Payments,
    string? Note);

/// <summary>What the terminal and the operation say about where a sale comes from.</summary>
/// <param name="TerminalId">The terminal.</param>
/// <param name="RegisterId">The register of the terminal.</param>
/// <param name="BranchId">The branch of the register.</param>
/// <param name="ClientCreatedAt">When the terminal created the operation.</param>
/// <param name="ClockSkewMs">The clock skew of the terminal, device minus server, as the last heartbeat measured it; null when unknown.</param>
public sealed record OfflineSaleContext(Guid TerminalId, Guid RegisterId, Guid BranchId, DateTimeOffset ClientCreatedAt, long? ClockSkewMs);

/// <summary>A conflict the application of an offline sale found (OFF-03 policy table).</summary>
/// <param name="Kind">The kind of conflict, e.g. <c>TOTALS_MISMATCH</c>.</param>
/// <param name="ClientVersion">What the client sent, as an object that serializes to JSON.</param>
/// <param name="ServerVersion">What the server computed or holds, as an object that serializes to JSON.</param>
public sealed record SaleSyncConflict(string Kind, object ClientVersion, object ServerVersion);

/// <summary>What applying an offline sale did.</summary>
/// <param name="SaleId">The sale.</param>
/// <param name="TicketNumber">The ticket number of the register (the number of the block, or the next consecutive one for a provisional number).</param>
/// <param name="ProvisionalTicketNumber">The provisional number the terminal printed, or null.</param>
/// <param name="LateSync">Whether the cash session was already closed.</param>
/// <param name="Conflicts">The conflicts to open.</param>
public sealed record SaleSyncOutcome(Guid SaleId, string TicketNumber, string? ProvisionalTicketNumber, bool LateSync, IReadOnlyList<SaleSyncConflict> Conflicts);

/// <summary>Applies the sales a terminal completed offline inside the transaction that Sync opened for the operation (OFF-02 RN-6 to RN-9).</summary>
public interface ISaleSyncApplier
{
    /// <summary>
    /// Validates the coherence of the document (SALE_INVALID), takes its ticket number (TICKET_NUMBER_INVALID), checks its cash session (CASH_SESSION_INVALID),
    /// stores it as charged, takes the stock with the offline origin, records the payments in the cash ledger, earns the points, counts the coupon, and publishes
    /// <c>sale.completed</c>. A total that differs from the recalculation and a coupon beyond its uses are reported as conflicts, not as failures.
    /// </summary>
    /// <param name="sale">The document of the sale.</param>
    /// <param name="context">Where it comes from.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The outcome, or the reason the sale cannot be applied.</returns>
    Task<Result<SaleSyncOutcome>> ApplyAsync(OfflineSale sale, OfflineSaleContext context, CancellationToken cancellationToken = default);
}
