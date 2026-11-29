// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Contracts.Events;

/// <summary>A payment was refunded because its sale was voided (one event per payment).</summary>
/// <param name="PaymentId">The payment.</param>
/// <param name="SaleId">The sale.</param>
/// <param name="TicketNumber">The ticket number.</param>
/// <param name="BranchId">The branch.</param>
/// <param name="CashSessionId">The cash session of the sale.</param>
/// <param name="MethodId">The payment method.</param>
/// <param name="MethodCode">The method code.</param>
/// <param name="Kind">The kind of the method.</param>
/// <param name="Currency">The currency.</param>
/// <param name="Amount">The amount refunded.</param>
/// <param name="RequiresManualRefund">True for non-cash payments: the money goes back to the customer outside the system.</param>
/// <param name="RefundSessionId">The session whose drawer paid a cash refund, or null.</param>
/// <param name="RefundedAt">When.</param>
[IntegrationEventType("payment.refunded")]
public sealed record PaymentRefunded(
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
    bool RequiresManualRefund,
    Guid? RefundSessionId,
    DateTimeOffset RefundedAt) : IIntegrationEvent;
