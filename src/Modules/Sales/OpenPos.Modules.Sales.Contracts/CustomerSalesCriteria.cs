// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Contracts;

/// <summary>Criteria of a customer history page.</summary>
/// <param name="CustomerId">The customer.</param>
/// <param name="From">Inclusive lower bound of <c>completed_at</c>.</param>
/// <param name="To">Exclusive upper bound of <c>completed_at</c>.</param>
/// <param name="Cursor">The cursor of the previous page, or null.</param>
/// <param name="Limit">The page size (normalized by the implementation).</param>
/// <param name="IncludeLines">Whether to load the lines of each sale.</param>
/// <param name="Sort">The sort (see <see cref="CustomerSalesSort"/>), or null for newest first.</param>
public sealed record CustomerSalesCriteria(Guid CustomerId, DateTimeOffset? From, DateTimeOffset? To, string? Cursor, int? Limit, bool IncludeLines, string? Sort = null);
