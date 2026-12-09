// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Sales;

/// <summary>Builds the integration events of a sale from the aggregate (the payload shape Reporting consumes).</summary>
internal static class SaleEventFactory
{
    /// <summary>The <c>sale.completed</c> event.</summary>
    /// <param name="sale">The completed sale.</param>
    /// <param name="completedAt">The completion instant.</param>
    /// <returns>The event.</returns>
    public static SaleCompleted Completed(Sale sale, DateTimeOffset completedAt) =>
        new(
            sale.Id,
            sale.TicketNumber!,
            sale.BranchId,
            sale.RegisterId,
            sale.TerminalId,
            sale.CashSessionId,
            sale.CashierId,
            sale.CustomerId,
            sale.Currency,
            sale.PricesIncludeTaxSnapshot,
            sale.Subtotal,
            sale.DiscountTotal,
            sale.TaxTotal,
            sale.Total,
            sale.RoundingAdjustment,
            sale.PaidTotal,
            sale.ChangeTotal,
            sale.OfflineOrigin,
            sale.IssuedAt,
            completedAt,
            Lines(sale),
            Taxes(sale),
            Payments(sale));

    /// <summary>The <c>sale.voided</c> event.</summary>
    /// <param name="sale">The voided sale.</param>
    /// <param name="refundSessionId">The session that paid the cash refund, or null.</param>
    /// <returns>The event.</returns>
    public static SaleVoided Voided(Sale sale, Guid? refundSessionId) =>
        new(
            sale.Id,
            sale.TicketNumber!,
            sale.BranchId,
            sale.RegisterId,
            sale.CashSessionId,
            refundSessionId,
            sale.CashierId,
            sale.CustomerId,
            sale.Currency,
            sale.Subtotal,
            sale.DiscountTotal,
            sale.TaxTotal,
            sale.Total,
            sale.VoidReason!,
            sale.VoidNote,
            sale.VoidedBy!.Value,
            sale.AuthorizedBy,
            sale.CompletedAt,
            sale.VoidedAt!.Value,
            Lines(sale),
            Taxes(sale),
            Payments(sale),
            sale.OfflineOrigin,
            sale.IssuedAt);

    private static IReadOnlyList<SaleCompletedLine> Lines(Sale sale)
    {
        var numbers = sale.Lines.ToDictionary(line => line.Id, line => line.LineNo);
        return
        [
            .. sale.Lines.OrderBy(line => line.LineNo).Select(line => new SaleCompletedLine(
                line.Id,
                line.LineNo,
                line.VariantId,
                line.Sku,
                line.Name,
                line.Quantity,
                line.UnitPrice,
                line.UnitCostSnapshot,
                line.GrossAmount,
                line.DiscountAmount,
                line.DocumentDiscountShare,
                line.NetAmount,
                line.TaxAmount,
                line.Total,
                [.. line.Taxes.OrderBy(tax => tax.Sequence).Select(tax => new SaleCompletedLineTax(tax.Name, TaxType(tax.Type), tax.Rate, tax.FiscalCode, tax.Base, tax.Amount))],
                line.IsModifier,
                line.ParentLineId is { } parent && numbers.TryGetValue(parent, out var parentNo) ? parentNo : null)),
        ];
    }

    private static IReadOnlyList<SaleCompletedTax> Taxes(Sale sale) =>
        [.. sale.TaxBreakdown.Select(entry => new SaleCompletedTax(entry.Name, TaxType(entry.Type), entry.Rate, entry.FiscalCode, entry.TaxableBase, entry.TaxAmount))];

    private static IReadOnlyList<SaleCompletedPayment> Payments(Sale sale) =>
        [
            .. sale.Payments.OrderBy(payment => payment.Position).Select(payment => new SaleCompletedPayment(
                payment.Id,
                payment.MethodId,
                payment.MethodCode,
                payment.MethodName,
                ReceiptBuilder.KindName(payment.Kind),
                payment.Amount,
                payment.TenderedAmount,
                payment.ChangeAmount,
                payment.Reference,
                payment.Status.ToString().ToUpperInvariant())),
        ];

    private static string TaxType(TaxRateType type) =>
        type switch
        {
            TaxRateType.FixedPerUnit => "FIXED_PER_UNIT",
            _ => "PERCENT",
        };
}
