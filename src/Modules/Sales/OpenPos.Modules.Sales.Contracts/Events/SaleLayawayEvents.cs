// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Contracts.Events;

/// <summary>
/// A DRAFT became a layaway ("separado", PAG-03): PARTIALLY_PAID with its first deposit, the stock reserved and no ticket number yet. Reporting does not
/// count it: the sale counts when <c>sale.completed</c> is published.
/// </summary>
/// <param name="SaleId">The sale.</param>
/// <param name="BranchId">The branch.</param>
/// <param name="RegisterId">The register where it was started.</param>
/// <param name="CashSessionId">The cash session that received the deposit.</param>
/// <param name="CashierId">The cashier.</param>
/// <param name="CustomerId">The customer.</param>
/// <param name="Currency">The currency.</param>
/// <param name="Total">The total of the sale, frozen.</param>
/// <param name="Paid">What the deposit paid, net of change.</param>
/// <param name="Balance">What is still pending.</param>
/// <param name="ExpiresAt">When the layaway expires.</param>
/// <param name="Payments">The payments of the deposit.</param>
[IntegrationEventType("sale.layaway_created")]
public sealed record SaleLayawayCreated(
    Guid SaleId,
    Guid BranchId,
    Guid RegisterId,
    Guid CashSessionId,
    Guid CashierId,
    Guid CustomerId,
    string Currency,
    [property: MoneyString] decimal Total,
    [property: MoneyString] decimal Paid,
    [property: MoneyString] decimal Balance,
    DateTimeOffset ExpiresAt,
    IReadOnlyList<SaleCompletedPayment> Payments) : IIntegrationEvent;

/// <summary>
/// Payments were received on a layaway (PAG-03 RN-3). When <c>Completed</c> they were the last ones: <c>sale.completed</c> follows in the same transaction.
/// </summary>
/// <param name="SaleId">The sale.</param>
/// <param name="BranchId">The branch.</param>
/// <param name="CashSessionId">The cash session that received the payments.</param>
/// <param name="CashierId">Who received them.</param>
/// <param name="CustomerId">The customer.</param>
/// <param name="Currency">The currency.</param>
/// <param name="Total">The total of the sale.</param>
/// <param name="Paid">What the layaway has received in all, net of change.</param>
/// <param name="Balance">What is still pending (zero when completed).</param>
/// <param name="Completed">Whether these payments completed the sale.</param>
/// <param name="TicketNumber">The ticket number, when completed.</param>
/// <param name="Payments">The payments just received.</param>
[IntegrationEventType("sale.layaway_payment_recorded")]
public sealed record SaleLayawayPaymentRecorded(
    Guid SaleId,
    Guid BranchId,
    Guid CashSessionId,
    Guid CashierId,
    Guid CustomerId,
    string Currency,
    [property: MoneyString] decimal Total,
    [property: MoneyString] decimal Paid,
    [property: MoneyString] decimal Balance,
    bool Completed,
    string? TicketNumber,
    IReadOnlyList<SaleCompletedPayment> Payments) : IIntegrationEvent;

/// <summary>
/// A layaway was cancelled (PAG-03 RN-6): the reservation was released and what had been paid was returned: cash leaves the open session, or the whole amount
/// is credited to the customer account when the refund method is STORE_CREDIT; non-cash payments are returned by hand (<c>ManualRefundAmount</c>).
/// </summary>
/// <param name="SaleId">The sale.</param>
/// <param name="BranchId">The branch.</param>
/// <param name="CustomerId">The customer.</param>
/// <param name="Currency">The currency.</param>
/// <param name="Total">The total of the sale.</param>
/// <param name="Paid">What the layaway had received.</param>
/// <param name="RefundMethod">CASH (cash out of the drawer) or STORE_CREDIT (credited to the customer).</param>
/// <param name="CashRefunded">What left the cash drawer.</param>
/// <param name="StoreCreditRefunded">What was credited to the customer account.</param>
/// <param name="ManualRefundAmount">What was paid by card, transfer or similar and has to be returned by hand.</param>
/// <param name="RefundSessionId">The open session the cash left, or null.</param>
/// <param name="Reason">Why the layaway was cancelled.</param>
/// <param name="CancelledBy">Who cancelled it.</param>
/// <param name="AuthorizedBy">The supervisor of the override, or null.</param>
/// <param name="CancelledAt">When it was cancelled.</param>
[IntegrationEventType("sale.layaway_cancelled")]
public sealed record SaleLayawayCancelled(
    Guid SaleId,
    Guid BranchId,
    Guid CustomerId,
    string Currency,
    [property: MoneyString] decimal Total,
    [property: MoneyString] decimal Paid,
    string RefundMethod,
    [property: MoneyString] decimal CashRefunded,
    [property: MoneyString] decimal StoreCreditRefunded,
    [property: MoneyString] decimal ManualRefundAmount,
    Guid? RefundSessionId,
    string Reason,
    Guid CancelledBy,
    Guid? AuthorizedBy,
    DateTimeOffset CancelledAt) : IIntegrationEvent;
