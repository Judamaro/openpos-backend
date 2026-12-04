// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Receipts;

/// <summary>
/// The neutral receipt (TIC-01, section 9): built only from the snapshots stored in the sale plus the legal data of the business, so a reprint never
/// depends on the current catalog (TIC-03 RN-1). Renderers turn it into ESC/POS, text, HTML or PDF.
/// </summary>
/// <param name="SaleId">The sale.</param>
/// <param name="TicketNumber">The ticket number.</param>
/// <param name="Status">COMPLETED, VOIDED or PARTIALLY_PAID (a layaway receipt has no ticket number yet).</param>
/// <param name="IsVoided">Whether the sale is voided (the receipt carries the legend).</param>
/// <param name="VoidLegend">The legend of a voided sale: <c>ANULADA</c>.</param>
/// <param name="IsCopy">Whether this is a reprint (<c>COPIA</c>).</param>
/// <param name="ReprintNumber">How many reprints the sale has, on a copy.</param>
/// <param name="ReprintedAt">When the copy was produced (UTC).</param>
/// <param name="Business">The legal data of the business.</param>
/// <param name="BranchName">The branch.</param>
/// <param name="RegisterName">The register.</param>
/// <param name="CashierName">The cashier.</param>
/// <param name="Customer">The customer, null for Consumidor final.</param>
/// <param name="IssuedAt">The server time the sale was completed (UTC).</param>
/// <param name="TimeZone">The IANA time zone of the business, to show the local time.</param>
/// <param name="Locale">The locale of the business.</param>
/// <param name="Currency">The currency.</param>
/// <param name="CurrencySymbol">The symbol.</param>
/// <param name="MinorUnits">The decimals of the currency.</param>
/// <param name="Lines">The lines.</param>
/// <param name="Subtotal">The sum of the bases.</param>
/// <param name="DiscountTotal">All discounts.</param>
/// <param name="Taxes">The taxes grouped by rate.</param>
/// <param name="TaxTotal">The taxes.</param>
/// <param name="Total">The total of the sale.</param>
/// <param name="RoundingAdjustment">The cash rounding adjustment.</param>
/// <param name="Payments">The payments.</param>
/// <param name="PaidTotal">The net payments.</param>
/// <param name="ChangeTotal">The change returned.</param>
/// <param name="OpensDrawer">Whether any payment method opens the cash drawer.</param>
/// <param name="QrContent">What the QR code encodes: the public receipt URL (<c>/r/{sale_id}</c>; the public page is Fase 2, TIC-02).</param>
/// <param name="CreditBalance">What the customer owes after a STORE_CREDIT sale ("Saldo pendiente", CLI-04 RN-7); null when the sale did not use store credit.</param>
/// <param name="Template">The template of the register for the paper width (only when the client asked for it).</param>
/// <param name="Layaway">Total, paid, balance and expiry of a layaway in progress (PAG-03 RN-8); null otherwise.</param>
/// <param name="Loyalty">The points the sale earned and the balance after them (CLI-03 RN-8); null when it earned none.</param>
public sealed record ReceiptDocument(
    Guid SaleId,
    string? TicketNumber,
    string Status,
    bool IsVoided,
    string? VoidLegend,
    bool IsCopy,
    int? ReprintNumber,
    DateTimeOffset? ReprintedAt,
    ReceiptBusiness Business,
    string? BranchName,
    string? RegisterName,
    string? CashierName,
    ReceiptCustomer? Customer,
    DateTimeOffset IssuedAt,
    string TimeZone,
    string Locale,
    string Currency,
    string CurrencySymbol,
    int MinorUnits,
    IReadOnlyList<ReceiptLine> Lines,
    [property: MoneyString] decimal Subtotal,
    [property: MoneyString] decimal DiscountTotal,
    IReadOnlyList<ReceiptTax> Taxes,
    [property: MoneyString] decimal TaxTotal,
    [property: MoneyString] decimal Total,
    [property: MoneyString] decimal RoundingAdjustment,
    IReadOnlyList<ReceiptPayment> Payments,
    [property: MoneyString] decimal PaidTotal,
    [property: MoneyString] decimal ChangeTotal,
    bool OpensDrawer,
    string QrContent,
    ReceiptTemplateRef? Template = null,
    [property: MoneyString] decimal? CreditBalance = null,
    ReceiptLayaway? Layaway = null,
    ReceiptLoyalty? Loyalty = null);

/// <summary>The figures of a layaway on its receipt: what the sale costs, what was paid, what is left and when the layaway expires.</summary>
/// <param name="Total">The total of the sale.</param>
/// <param name="Paid">What was paid so far, net of change.</param>
/// <param name="Balance">What is still pending.</param>
/// <param name="ExpiresAt">When the layaway expires (UTC).</param>
public sealed record ReceiptLayaway(
    [property: MoneyString] decimal Total,
    [property: MoneyString] decimal Paid,
    [property: MoneyString] decimal Balance,
    DateTimeOffset ExpiresAt);

/// <summary>The loyalty points of a sale on its receipt: what it earned and what the customer has after it.</summary>
/// <param name="Earned">The points the sale earned.</param>
/// <param name="Balance">The points the customer has after the sale.</param>
public sealed record ReceiptLoyalty(int Earned, int Balance);
