// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Voids;

/// <summary>What a fiscal plugin needs to cancel the electronic document of a sale that is being voided.</summary>
/// <param name="SaleId">The sale.</param>
/// <param name="TicketNumber">The ticket number.</param>
/// <param name="Total">The total of the sale.</param>
/// <param name="ReasonCode">The void reason.</param>
public sealed record FiscalVoidContext(Guid SaleId, string TicketNumber, decimal Total, string ReasonCode);
