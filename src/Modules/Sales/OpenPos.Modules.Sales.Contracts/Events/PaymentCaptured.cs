// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Contracts.Events;

/// <summary>A payment of a completing sale was captured (one event per payment).</summary>
/// <param name="PaymentId">The payment.</param>
/// <param name="SaleId">The sale.</param>
/// <param name="TicketNumber">The ticket number.</param>
/// <param name="BranchId">The branch.</param>
/// <param name="CashSessionId">The cash session.</param>
/// <param name="MethodId">The payment method.</param>
/// <param name="MethodCode">The method code.</param>
/// <param name="Kind">The kind of the method.</param>
/// <param name="Currency">The currency.</param>
/// <param name="Amount">The net amount applied to the sale.</param>
/// <param name="TenderedAmount">The money handed over (cash only).</param>
/// <param name="ChangeAmount">The change returned.</param>
/// <param name="Reference">The reference, if any (never card data).</param>
/// <param name="CapturedAt">When.</param>
[IntegrationEventType("payment.captured")]
public sealed record PaymentCaptured(
    Guid PaymentId,
    Guid SaleId,
    string TicketNumber,
    Guid BranchId,
    Guid CashSessionId,
    Guid MethodId,
    string MethodCode,
    string Kind,
    string Currency,
    [property: MoneyString] decimal Amount,
    [property: MoneyString] decimal? TenderedAmount,
    [property: MoneyString] decimal ChangeAmount,
    string? Reference,
    DateTimeOffset CapturedAt) : IIntegrationEvent;
