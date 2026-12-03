// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.History;

/// <summary>GET /customers/{id}/sales.</summary>
/// <param name="CustomerId">The customer.</param>
/// <param name="From">Inclusive lower bound of the sale date.</param>
/// <param name="To">Exclusive upper bound of the sale date.</param>
/// <param name="Cursor">Cursor of the previous page.</param>
/// <param name="Limit">Page size.</param>
/// <param name="Sort">Sort (<c>completed_at</c>, <c>total</c>, <c>ticket_number</c>; <c>-</c> for descending), or null for newest first.</param>
public sealed record ListCustomerSalesQuery(Guid CustomerId, DateTimeOffset? From, DateTimeOffset? To, string? Cursor, int? Limit, string? Sort = null) : IQuery<CustomerSalesPageDto>;
