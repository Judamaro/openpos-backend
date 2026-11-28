// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Contracts.Events;

/// <summary>The client reported that it printed the receipt (TIC-01).</summary>
/// <param name="SaleId">The sale.</param>
/// <param name="TicketNumber">The ticket number.</param>
/// <param name="BranchId">The branch.</param>
/// <param name="PrinterId">The printer, if the client named one.</param>
[IntegrationEventType("receipt.printed")]
public sealed record ReceiptPrinted(Guid SaleId, string TicketNumber, Guid BranchId, Guid? PrinterId) : IIntegrationEvent;
