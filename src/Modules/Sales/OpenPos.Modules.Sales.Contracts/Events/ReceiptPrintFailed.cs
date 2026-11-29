// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Contracts.Events;

/// <summary>The client reported that it could not print the receipt; the sale is untouched (TIC-01 RN-5).</summary>
/// <param name="SaleId">The sale.</param>
/// <param name="TicketNumber">The ticket number.</param>
/// <param name="BranchId">The branch.</param>
/// <param name="PrinterId">The printer, if the client named one.</param>
/// <param name="Error">What the client reported.</param>
[IntegrationEventType("receipt.print_failed")]
public sealed record ReceiptPrintFailed(Guid SaleId, string TicketNumber, Guid BranchId, Guid? PrinterId, string? Error) : IIntegrationEvent;
