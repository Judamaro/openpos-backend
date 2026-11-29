// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.Customers;

/// <summary>GET /customers/search: accent- and case-insensitive search by name, document, phone or e-mail.</summary>
/// <param name="Q">What the user typed.</param>
/// <param name="Limit">The maximum number of results (10 by default, 50 at most).</param>
public sealed record SearchCustomersQuery(string? Q, int? Limit) : IQuery<IReadOnlyList<CustomerSearchResultDto>>;

/// <summary>GET /customers/{id}.</summary>
/// <param name="Id">The customer id.</param>
public sealed record GetCustomerQuery(Guid Id) : IQuery<CustomerDto>;

/// <summary>GET /customers/{id}/export: the data held about the customer (habeas data).</summary>
/// <param name="Id">The customer id.</param>
public sealed record ExportCustomerQuery(Guid Id) : IQuery<CustomerExportDto>;
