// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Contracts.Events;

/// <summary>One payment of a completed or voided sale.</summary>
/// <param name="PaymentId">The payment.</param>
/// <param name="MethodId">The payment method.</param>
/// <param name="MethodCode">The code of the method at the time of the sale.</param>
/// <param name="MethodName">The name of the method at the time of the sale.</param>
/// <param name="Kind">The kind: <c>CASH</c>, <c>CARD</c>, <c>TRANSFER</c>, <c>VOUCHER</c>, <c>STORE_CREDIT</c> or <c>OTHER</c>.</param>
/// <param name="Amount">The net amount applied to the sale (cash: tendered minus change).</param>
/// <param name="TenderedAmount">The money handed over (cash only).</param>
/// <param name="ChangeAmount">The change returned.</param>
/// <param name="Reference">The reference of the card terminal or the transfer.</param>
/// <param name="Status">The status of the payment: <c>CAPTURED</c> or <c>REFUNDED</c>.</param>
public sealed record SaleCompletedPayment(
    Guid PaymentId,
    Guid MethodId,
    string MethodCode,
    string MethodName,
    string Kind,
    [property: MoneyString] decimal Amount,
    [property: MoneyString] decimal? TenderedAmount,
    [property: MoneyString] decimal ChangeAmount,
    string? Reference,
    string Status);
