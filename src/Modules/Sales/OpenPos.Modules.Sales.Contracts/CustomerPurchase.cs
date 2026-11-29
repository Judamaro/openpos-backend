// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Contracts;

/// <summary>A completed sale of a customer as the stats verification reads it.</summary>
/// <param name="CustomerId">The customer.</param>
/// <param name="SaleId">The sale.</param>
/// <param name="Total">The total.</param>
/// <param name="CompletedAt">When it was completed.</param>
/// <param name="Lines">The lines.</param>
public sealed record CustomerPurchase(Guid CustomerId, Guid SaleId, decimal Total, DateTimeOffset CompletedAt, IReadOnlyList<CustomerSaleLine> Lines);
