// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Receipts;

/// <summary>Response of the print-status call.</summary>
/// <param name="SaleId">The sale.</param>
/// <param name="TicketNumber">The ticket number.</param>
/// <param name="Status">The sale status (unchanged).</param>
/// <param name="PrintStatus">NONE, PRINTED or FAILED.</param>
/// <param name="Version">The version of the sale.</param>
public sealed record PrintStatusDto(Guid SaleId, string TicketNumber, SaleStatus Status, string PrintStatus, int Version) : IVersioned;
