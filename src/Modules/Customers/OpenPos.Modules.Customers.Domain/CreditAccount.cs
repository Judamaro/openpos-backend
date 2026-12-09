// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Domain;

/// <summary>The state of the credit account of a customer as the ledger and the customer row give it, read under the row lock.</summary>
/// <param name="CustomerId">The customer.</param>
/// <param name="IsSystem">Whether this is the system customer "Consumidor final".</param>
/// <param name="IsAnonymized">Whether the personal data was erased.</param>
/// <param name="Enabled">Whether the customer may buy on credit.</param>
/// <param name="Limit">The credit limit.</param>
/// <param name="Balance">What the customer owes: positive owes, negative holds a credit in their favour.</param>
/// <param name="IsArchived">Whether the customer was merged into another one: it takes no new charges, only the reversal of what it already had.</param>
public sealed record CreditAccount(Guid CustomerId, bool IsSystem, bool IsAnonymized, bool Enabled, decimal Limit, decimal Balance, bool IsArchived = false)
{
    /// <summary>Gets what can still be charged: the limit minus the balance, never negative, and zero when credit is not enabled.</summary>
    public decimal Available => CreditRules.Available(Enabled, Limit, Balance);
}
