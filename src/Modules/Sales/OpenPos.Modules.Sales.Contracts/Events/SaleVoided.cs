// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Contracts.Events;

/// <summary>
/// A completed sale was voided (POS-06). Carries the spec payload (<c>sale_id</c>, <c>total</c>, <c>reason</c>, <c>actor_id</c>, <c>authorized_by</c>) plus the
/// document that was reversed, so a consumer can undo what <c>sale.completed</c> added without reading the sales tables.
/// </summary>
/// <param name="SaleId">The sale.</param>
/// <param name="TicketNumber">The ticket number (kept).</param>
/// <param name="BranchId">The branch.</param>
/// <param name="RegisterId">The register of the sale.</param>
/// <param name="CashSessionId">The cash session of the sale.</param>
/// <param name="RefundSessionId">The open session where the cash refund was recorded, or null when no cash was refunded.</param>
/// <param name="CashierId">The cashier of the sale.</param>
/// <param name="CustomerId">The customer.</param>
/// <param name="Currency">The currency.</param>
/// <param name="Subtotal">The sum of the bases.</param>
/// <param name="DiscountTotal">The discounts.</param>
/// <param name="TaxTotal">The taxes.</param>
/// <param name="Total">The total of the sale.</param>
/// <param name="Reason">The void reason code.</param>
/// <param name="Note">The note.</param>
/// <param name="ActorId">Who voided the sale.</param>
/// <param name="AuthorizedBy">The supervisor of the override, or null.</param>
/// <param name="CompletedAt">When the sale was completed.</param>
/// <param name="VoidedAt">When it was voided.</param>
/// <param name="Lines">The lines that were reversed.</param>
/// <param name="Taxes">The tax breakdown.</param>
/// <param name="Payments">The payments, now REFUNDED.</param>
/// <param name="OfflineOrigin">Whether the sale was made offline (additive, false when absent).</param>
/// <param name="IssuedAt">When the sale was made; with <paramref name="OfflineOrigin"/> it decides the day the sale counted on (additive, null when absent).</param>
[IntegrationEventType("sale.voided")]
public sealed record SaleVoided(
    Guid SaleId,
    string TicketNumber,
    Guid BranchId,
    Guid RegisterId,
    Guid CashSessionId,
    Guid? RefundSessionId,
    Guid CashierId,
    Guid CustomerId,
    string Currency,
    [property: MoneyString] decimal Subtotal,
    [property: MoneyString] decimal DiscountTotal,
    [property: MoneyString] decimal TaxTotal,
    [property: MoneyString] decimal Total,
    string Reason,
    string? Note,
    Guid ActorId,
    Guid? AuthorizedBy,
    DateTimeOffset? CompletedAt,
    DateTimeOffset VoidedAt,
    IReadOnlyList<SaleCompletedLine> Lines,
    IReadOnlyList<SaleCompletedTax> Taxes,
    IReadOnlyList<SaleCompletedPayment> Payments,
    bool OfflineOrigin = false,
    DateTimeOffset? IssuedAt = null) : IIntegrationEvent;
