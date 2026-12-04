// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Contracts.Events;

/// <summary>A customer was created. The payload carries no more personal data than the name: consumers read the rest through the API.</summary>
/// <param name="CustomerId">The customer id.</param>
/// <param name="Type">The customer type, upper case (<c>PERSON</c> or <c>COMPANY</c>).</param>
/// <param name="FullName">The full name.</param>
[IntegrationEventType("customer.created")]
public sealed record CustomerCreated(Guid CustomerId, string Type, string FullName) : IIntegrationEvent;

/// <summary>A customer was changed; <paramref name="ChangedFields"/> lists the fields that changed (no values: they are personal data).</summary>
/// <param name="CustomerId">The customer id.</param>
/// <param name="ChangedFields">The wire names of the fields that changed.</param>
[IntegrationEventType("customer.updated")]
public sealed record CustomerUpdated(Guid CustomerId, IReadOnlyList<string> ChangedFields) : IIntegrationEvent;

/// <summary>The personal data of the customer was erased; the id (and the sales that point at it) remain.</summary>
/// <param name="CustomerId">The customer id.</param>
[IntegrationEventType("customer.anonymized")]
public sealed record CustomerAnonymized(Guid CustomerId) : IIntegrationEvent;

/// <summary>A sale was charged to the credit account of a customer (CLI-04).</summary>
/// <param name="CustomerId">The customer.</param>
/// <param name="EntryId">The ledger line.</param>
/// <param name="SaleId">The sale.</param>
/// <param name="Amount">What the sale charged.</param>
/// <param name="BalanceAfter">What the customer owes after the charge.</param>
[IntegrationEventType("customer.credit_charged")]
public sealed record CustomerCreditCharged(
    Guid CustomerId,
    Guid EntryId,
    Guid SaleId,
    [property: MoneyString] decimal Amount,
    [property: MoneyString] decimal BalanceAfter) : IIntegrationEvent;

/// <summary>A customer paid ("abono") on the credit account; cash ones are in the drawer of the cash session (CLI-04).</summary>
/// <param name="CustomerId">The customer.</param>
/// <param name="PaymentId">The payment (the ledger line).</param>
/// <param name="CashSessionId">The cash session that received the money.</param>
/// <param name="MethodId">The payment method.</param>
/// <param name="Amount">The amount paid.</param>
/// <param name="BalanceAfter">What the customer owes after the payment.</param>
/// <param name="Reference">The reference of the payment, if any.</param>
[IntegrationEventType("customer.credit_payment_recorded")]
public sealed record CustomerCreditPaymentRecorded(
    Guid CustomerId,
    Guid PaymentId,
    Guid CashSessionId,
    Guid MethodId,
    [property: MoneyString] decimal Amount,
    [property: MoneyString] decimal BalanceAfter,
    string? Reference) : IIntegrationEvent;

/// <summary>The credit account of a customer was corrected by hand (CLI-04).</summary>
/// <param name="CustomerId">The customer.</param>
/// <param name="EntryId">The ledger line.</param>
/// <param name="Amount">The signed adjustment: positive owes more, negative owes less.</param>
/// <param name="BalanceAfter">What the customer owes after the adjustment.</param>
/// <param name="Reason">The reason.</param>
[IntegrationEventType("customer.credit_adjusted")]
public sealed record CustomerCreditAdjusted(
    Guid CustomerId,
    Guid EntryId,
    [property: MoneyString] decimal Amount,
    [property: MoneyString] decimal BalanceAfter,
    string Reason) : IIntegrationEvent;

/// <summary>A completed sale earned loyalty points for the customer (CLI-03).</summary>
/// <param name="CustomerId">The customer.</param>
/// <param name="EntryId">The ledger line.</param>
/// <param name="SaleId">The sale.</param>
/// <param name="Points">The points earned.</param>
/// <param name="BalanceAfter">The points the customer has after the earn.</param>
[IntegrationEventType("loyalty.points_earned")]
public sealed record LoyaltyPointsEarned(Guid CustomerId, Guid EntryId, Guid SaleId, int Points, int BalanceAfter) : IIntegrationEvent;

/// <summary>A sale redeemed loyalty points of the customer as a discount (CLI-03).</summary>
/// <param name="CustomerId">The customer.</param>
/// <param name="EntryId">The ledger line.</param>
/// <param name="SaleId">The sale.</param>
/// <param name="Points">The points redeemed.</param>
/// <param name="Amount">The discount they gave.</param>
/// <param name="BalanceAfter">The points the customer has after the redemption.</param>
[IntegrationEventType("loyalty.points_redeemed")]
public sealed record LoyaltyPointsRedeemed(
    Guid CustomerId,
    Guid EntryId,
    Guid SaleId,
    int Points,
    [property: MoneyString] decimal Amount,
    int BalanceAfter) : IIntegrationEvent;
