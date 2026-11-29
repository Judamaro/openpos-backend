// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Contracts;

/// <summary>A sale in a customer's history (CLI-02 RN-1). <c>Status</c> is <c>COMPLETED</c>, <c>VOIDED</c> or <c>PARTIALLY_PAID</c> (reserved).</summary>
/// <param name="SaleId">The sale.</param>
/// <param name="TicketNumber">The ticket number.</param>
/// <param name="Status">The status.</param>
/// <param name="Total">The total of the sale.</param>
/// <param name="Currency">The currency.</param>
/// <param name="BranchId">The branch.</param>
/// <param name="CashierId">The cashier.</param>
/// <param name="CompletedAt">When it was completed.</param>
/// <param name="VoidedAt">When it was voided, if it was.</param>
/// <param name="Lines">The lines, or null when the detail was not requested.</param>
public sealed record CustomerSaleEntry(
    Guid SaleId,
    string? TicketNumber,
    string Status,
    decimal Total,
    string Currency,
    Guid BranchId,
    Guid CashierId,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? VoidedAt,
    IReadOnlyList<CustomerSaleLine>? Lines);
