// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Contracts;

/// <summary>A page of a customer's history with the cursor of the next page.</summary>
/// <param name="Items">The sales, newest first.</param>
/// <param name="NextCursor">The opaque cursor of the next page, or null on the last page.</param>
public sealed record CustomerSalesPage(IReadOnlyList<CustomerSaleEntry> Items, string? NextCursor);
