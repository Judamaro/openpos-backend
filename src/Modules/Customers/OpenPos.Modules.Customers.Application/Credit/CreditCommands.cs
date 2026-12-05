// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.Credit;

/// <summary>PUT /customers/{id}/credit: enables or disables credit and sets the limit (CLI-04 RN-1).</summary>
/// <param name="CustomerId">The customer.</param>
/// <param name="ExpectedVersion">The version of the customer the client read (If-Match).</param>
/// <param name="Enabled">Whether the customer may buy on credit.</param>
/// <param name="Limit">The credit limit, zero or more.</param>
[Audited(PermissionCodes.CustomersCreditManage)]
public sealed record SetCustomerCreditCommand(Guid CustomerId, int ExpectedVersion, bool Enabled, [property: MoneyString] decimal Limit) : ICommand<CreditSettingsDto>;

/// <summary>POST /customers/{id}/credit/adjustments: a correction of the balance, positive or negative, with a reason (CLI-04 RN-2).</summary>
/// <param name="CustomerId">The customer.</param>
/// <param name="Amount">The signed amount: positive owes more, negative owes less.</param>
/// <param name="Reason">Why the balance is corrected.</param>
[Audited(PermissionCodes.CustomersCreditManage)]
public sealed record AdjustCustomerCreditCommand(Guid CustomerId, [property: MoneyString] decimal Amount, string? Reason) : ICommand<CreditMovementDto>;

/// <summary>
/// POST /customers/{id}/credit/payments: a payment ("abono") on the account, received in the open cash session of the caller (CLI-04 RN-5). Retries
/// with the same <c>Idempotency-Key</c> return the same payment.
/// </summary>
/// <param name="CustomerId">The customer.</param>
/// <param name="MethodId">The payment method; not a STORE_CREDIT one.</param>
/// <param name="Amount">The amount, at most the balance.</param>
/// <param name="Reference">The reference of a card voucher or transfer; never card data.</param>
/// <param name="Note">A free note.</param>
/// <param name="IdempotencyKey">The idempotency key.</param>
[Audited(PermissionCodes.CustomersCreditPayment)]
public sealed record RecordCreditPaymentCommand(Guid CustomerId, Guid MethodId, [property: MoneyString] decimal Amount, string? Reference, string? Note, string? IdempotencyKey)
    : ICommand<CreditMovementDto>, IIdempotentCommand;

/// <summary>GET /customers/{id}/credit.</summary>
/// <param name="CustomerId">The customer.</param>
/// <param name="Cursor">The cursor of the previous page.</param>
/// <param name="Limit">The page size.</param>
public sealed record GetCustomerCreditQuery(Guid CustomerId, string? Cursor, int? Limit) : IQuery<CreditAccountDto>;

/// <summary>GET /customers/{id}/credit/payments/{payment_id}/receipt.</summary>
/// <param name="CustomerId">The customer.</param>
/// <param name="PaymentId">The payment.</param>
public sealed record GetCreditPaymentReceiptQuery(Guid CustomerId, Guid PaymentId) : IQuery<CreditPaymentReceiptDto>;

/// <summary>GET /customers: the customers with their credit data, optionally only those that owe.</summary>
/// <param name="Q">What the user typed.</param>
/// <param name="WithBalance">Only customers with a balance greater than zero.</param>
/// <param name="Cursor">The cursor of the previous page.</param>
/// <param name="Limit">The page size.</param>
public sealed record ListCustomersQuery(string? Q, bool WithBalance, string? Cursor, int? Limit) : IQuery<CursorPage<CustomerListItemDto>>;

/// <summary>The keyset position of the customer list.</summary>
/// <param name="Name">The full name of the last customer.</param>
/// <param name="Id">Its id.</param>
public sealed record CustomerListPosition(string Name, Guid Id);

/// <summary>The keyset position of the ledger.</summary>
/// <param name="Seq">The seq of the last line.</param>
public sealed record CreditEntryPosition(long Seq);
