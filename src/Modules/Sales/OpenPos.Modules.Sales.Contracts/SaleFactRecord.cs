// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Contracts;

/// <summary>A sale as the reporting facts need it: the same shape as the <c>sale.completed</c> event, plus the void instant.</summary>
/// <param name="SaleId">The sale.</param>
/// <param name="TicketNumber">The ticket number.</param>
/// <param name="BranchId">The branch.</param>
/// <param name="RegisterId">The register.</param>
/// <param name="CashierId">The cashier.</param>
/// <param name="CustomerId">The customer.</param>
/// <param name="Currency">The currency.</param>
/// <param name="CompletedAt">When it was completed.</param>
/// <param name="VoidedAt">When it was voided, or null when it still counts.</param>
/// <param name="Lines">The lines (taxes of each line are not filled).</param>
/// <param name="Payments">The payments.</param>
public sealed record SaleFactRecord(
    Guid SaleId,
    string TicketNumber,
    Guid BranchId,
    Guid RegisterId,
    Guid CashierId,
    Guid CustomerId,
    string Currency,
    DateTimeOffset CompletedAt,
    DateTimeOffset? VoidedAt,
    IReadOnlyList<Events.SaleCompletedLine> Lines,
    IReadOnlyList<Events.SaleCompletedPayment> Payments);
