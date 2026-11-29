// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Contracts.Events;

/// <summary>A receipt was reprinted as a copy (TIC-03).</summary>
/// <param name="SaleId">The sale.</param>
/// <param name="TicketNumber">The ticket number.</param>
/// <param name="BranchId">The branch.</param>
/// <param name="ReprintNumber">How many reprints the sale has now.</param>
/// <param name="ActorId">Who reprinted.</param>
/// <param name="ReprintedAt">When.</param>
[IntegrationEventType("receipt.reprinted")]
public sealed record ReceiptReprinted(Guid SaleId, string TicketNumber, Guid BranchId, int ReprintNumber, Guid? ActorId, DateTimeOffset ReprintedAt) : IIntegrationEvent;
