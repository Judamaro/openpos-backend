// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.History;

/// <summary>GET /customers/{id}/stats.</summary>
/// <param name="CustomerId">The customer.</param>
public sealed record GetCustomerStatsQuery(Guid CustomerId) : IQuery<CustomerStatsDto>;
