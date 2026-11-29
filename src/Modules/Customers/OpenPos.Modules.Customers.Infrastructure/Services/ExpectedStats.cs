// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Services;

/// <summary>Recomputed <c>customer_stats</c> row.</summary>
/// <param name="CustomerId">The customer.</param>
/// <param name="PurchasesCount">The purchases.</param>
/// <param name="TotalSpent">The total spent.</param>
/// <param name="AvgTicket">The average ticket.</param>
/// <param name="LastPurchaseAt">The latest purchase.</param>
/// <param name="Currency">The currency.</param>
internal sealed record ExpectedStats(Guid CustomerId, int PurchasesCount, decimal TotalSpent, decimal AvgTicket, DateTimeOffset? LastPurchaseAt, string? Currency);
