// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.History;

/// <summary>GET /customers/{id}/stats (CLI-02 RN-2).</summary>
/// <param name="CustomerId">The customer.</param>
/// <param name="PurchasesCount">Purchases, voided ones excluded.</param>
/// <param name="TotalSpent">Total spent, voided ones excluded.</param>
/// <param name="AvgTicket">Average ticket.</param>
/// <param name="LastPurchaseAt">Latest purchase.</param>
/// <param name="Currency">Currency of the amounts.</param>
/// <param name="TopProducts">The five most bought products.</param>
/// <param name="UpdatedAt">When the metrics were last updated.</param>
public sealed record CustomerStatsDto(
    Guid CustomerId,
    int PurchasesCount,
    [property: MoneyString] decimal TotalSpent,
    [property: MoneyString] decimal AvgTicket,
    DateTimeOffset? LastPurchaseAt,
    string? Currency,
    IReadOnlyList<TopProductDto> TopProducts,
    DateTimeOffset? UpdatedAt);
