// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.History;

/// <summary>A page of the history.</summary>
/// <param name="Data">The sales, newest first.</param>
/// <param name="NextCursor">The cursor of the next page.</param>
public sealed record CustomerSalesPageDto(IReadOnlyList<CustomerSaleDto> Data, string? NextCursor);
