// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Endpoints;

/// <summary>PUT /customers/{id}/credit body.</summary>
/// <param name="Enabled">Whether the customer may buy on credit.</param>
/// <param name="Limit">The credit limit.</param>
public sealed record SetCreditRequest(bool Enabled, [property: MoneyString] decimal Limit);

/// <summary>POST /customers/{id}/credit/adjustments body.</summary>
/// <param name="Amount">The signed amount.</param>
/// <param name="Reason">The reason.</param>
public sealed record AdjustCreditRequest([property: MoneyString] decimal Amount, string? Reason);

/// <summary>POST /customers/{id}/credit/payments body.</summary>
/// <param name="MethodId">The payment method.</param>
/// <param name="Amount">The amount.</param>
/// <param name="Reference">The reference.</param>
/// <param name="Note">The note.</param>
public sealed record CreditPaymentRequest(Guid MethodId, [property: MoneyString] decimal Amount, string? Reference, string? Note);
