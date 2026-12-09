// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Domain;

/// <summary>The loyalty account of a customer as the ledger and the customer row give it, read under the row lock.</summary>
/// <param name="CustomerId">The customer.</param>
/// <param name="IsSystem">Whether this is the system customer "Consumidor final".</param>
/// <param name="IsAnonymized">Whether the personal data was erased.</param>
/// <param name="Balance">The points of the customer; it can be negative after the void of a sale whose points were already spent.</param>
/// <param name="IsArchived">Whether the customer was merged into another one: it neither earns nor redeems points.</param>
public sealed record LoyaltyAccount(Guid CustomerId, bool IsSystem, bool IsAnonymized, int Balance, bool IsArchived = false);
