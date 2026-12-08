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
/// <param name="OfflineOrigin">Whether the sale was made offline.</param>
/// <param name="IssuedAt">When the sale was made (corrected for the clock skew of an offline terminal); null when unknown.</param>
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
    IReadOnlyList<Events.SaleCompletedPayment> Payments,
    bool OfflineOrigin = false,
    DateTimeOffset? IssuedAt = null)
{
    /// <summary>
    /// Gets the instant that decides the business day of the sale in the reports (OFF-04 RN-2): the <c>issued_at</c> of a sale made offline, because
    /// <c>completed_at</c> is only the moment it was synchronized; the completion instant of any other sale.
    /// </summary>
    public DateTimeOffset SaleAt => OfflineOrigin && IssuedAt is { } issued ? issued : CompletedAt;
}
