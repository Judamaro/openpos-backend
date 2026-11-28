// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.Abstractions;

/// <summary>The stored metrics of a customer.</summary>
/// <param name="PurchasesCount">The purchases.</param>
/// <param name="TotalSpent">The total spent.</param>
/// <param name="AvgTicket">The average ticket.</param>
/// <param name="LastPurchaseAt">The latest purchase.</param>
/// <param name="Currency">The currency.</param>
/// <param name="UpdatedAt">When the row changed.</param>
/// <param name="TopProducts">The five most bought products.</param>
public sealed record CustomerStatsView(
    int PurchasesCount,
    decimal TotalSpent,
    decimal AvgTicket,
    DateTimeOffset? LastPurchaseAt,
    string? Currency,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<TopProductView> TopProducts);
