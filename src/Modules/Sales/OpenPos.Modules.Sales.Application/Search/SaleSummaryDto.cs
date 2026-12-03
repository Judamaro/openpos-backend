// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Search;

/// <summary>A row of the sales search (TIC-03 RN-5).</summary>
/// <param name="Id">The sale.</param>
/// <param name="TicketNumber">The ticket number.</param>
/// <param name="Status">The status.</param>
/// <param name="Total">The total.</param>
/// <param name="Currency">The currency.</param>
/// <param name="CustomerId">The customer.</param>
/// <param name="CashierId">The cashier.</param>
/// <param name="RegisterId">The register.</param>
/// <param name="CashSessionId">The cash session.</param>
/// <param name="CompletedAt">When it was completed.</param>
/// <param name="VoidedAt">When it was voided.</param>
/// <param name="ReprintCount">How many reprints it has.</param>
/// <param name="ParkedLabel">The label of a parked sale (POS-02).</param>
/// <param name="ParkedAt">When the sale was parked.</param>
/// <param name="ParkedBy">Who parked the sale.</param>
public sealed record SaleSummaryDto(
    Guid Id,
    string? TicketNumber,
    string Status,
    [property: MoneyString] decimal Total,
    string Currency,
    Guid CustomerId,
    Guid CashierId,
    Guid RegisterId,
    Guid CashSessionId,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? VoidedAt,
    int ReprintCount,
    string? ParkedLabel = null,
    DateTimeOffset? ParkedAt = null,
    Guid? ParkedBy = null);
