// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.History;

/// <summary>A sale of the history: date, ticket, total and status for everyone with <c>customers.read</c>; <c>lines</c> only with <c>customers.history.read</c>.</summary>
/// <param name="SaleId">The sale.</param>
/// <param name="TicketNumber">The ticket number.</param>
/// <param name="Status">COMPLETED, VOIDED (marked) or PARTIALLY_PAID (reserved).</param>
/// <param name="Voided">Whether the sale was voided.</param>
/// <param name="Total">The total.</param>
/// <param name="Currency">The currency.</param>
/// <param name="CompletedAt">The date of the sale.</param>
/// <param name="VoidedAt">When it was voided.</param>
/// <param name="BranchId">The branch (detail only).</param>
/// <param name="CashierId">The cashier (detail only).</param>
/// <param name="Lines">The lines (detail only).</param>
public sealed record CustomerSaleDto(
    Guid SaleId,
    string? TicketNumber,
    string Status,
    bool Voided,
    [property: MoneyString] decimal Total,
    string Currency,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? VoidedAt,
    Guid? BranchId,
    Guid? CashierId,
    IReadOnlyList<CustomerSaleLineDto>? Lines);
