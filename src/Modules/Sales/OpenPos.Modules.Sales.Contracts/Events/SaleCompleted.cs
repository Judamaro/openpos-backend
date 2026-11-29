// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Contracts.Events;

/// <summary>
/// A sale was completed (PAG-01): the whole document with its lines, taxes and payments. Reporting builds customer stats and the daily facts from it.
/// Amounts are in <paramref name="Currency"/>;.
/// </summary>
/// <param name="SaleId">The sale.</param>
/// <param name="TicketNumber">The consecutive ticket number of the register.</param>
/// <param name="BranchId">The branch.</param>
/// <param name="RegisterId">The register.</param>
/// <param name="TerminalId">The terminal.</param>
/// <param name="CashSessionId">The cash session the sale belongs to.</param>
/// <param name="CashierId">The cashier.</param>
/// <param name="CustomerId">The customer (Consumidor final included).</param>
/// <param name="Currency">The currency.</param>
/// <param name="PricesIncludeTax">The price mode the sale was made with.</param>
/// <param name="Subtotal">The sum of the bases.</param>
/// <param name="DiscountTotal">Line discounts plus the document discount.</param>
/// <param name="TaxTotal">The taxes.</param>
/// <param name="Total">Subtotal plus taxes.</param>
/// <param name="RoundingAdjustment">The cash rounding adjustment (outside the taxes).</param>
/// <param name="PaidTotal">The net payments (total plus rounding adjustment).</param>
/// <param name="ChangeTotal">The change returned.</param>
/// <param name="OfflineOrigin">Whether the sale was made offline.</param>
/// <param name="IssuedAt">The instant the taxes were resolved at.</param>
/// <param name="CompletedAt">The server time of the completion.</param>
/// <param name="Lines">The lines.</param>
/// <param name="Taxes">The tax breakdown.</param>
/// <param name="Payments">The payments.</param>
[IntegrationEventType("sale.completed")]
public sealed record SaleCompleted(
    Guid SaleId,
    string TicketNumber,
    Guid BranchId,
    Guid RegisterId,
    Guid TerminalId,
    Guid CashSessionId,
    Guid CashierId,
    Guid CustomerId,
    string Currency,
    bool PricesIncludeTax,
    [property: MoneyString] decimal Subtotal,
    [property: MoneyString] decimal DiscountTotal,
    [property: MoneyString] decimal TaxTotal,
    [property: MoneyString] decimal Total,
    [property: MoneyString] decimal RoundingAdjustment,
    [property: MoneyString] decimal PaidTotal,
    [property: MoneyString] decimal ChangeTotal,
    bool OfflineOrigin,
    DateTimeOffset IssuedAt,
    DateTimeOffset CompletedAt,
    IReadOnlyList<SaleCompletedLine> Lines,
    IReadOnlyList<SaleCompletedTax> Taxes,
    IReadOnlyList<SaleCompletedPayment> Payments) : IIntegrationEvent;
