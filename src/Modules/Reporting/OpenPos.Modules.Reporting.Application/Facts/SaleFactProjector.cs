// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Facts;

/// <summary>
/// Turns a sale into fact rows (pure). The modifier sub-lines of a line (CAT-05) add money and cost to the row of the variant of their parent but no units and no counts. Used by the consumers of <c>sale.completed</c> / <c>sale.voided</c>, by the nightly rebuild and by the live
/// reading of today for the dashboard, so the three can never disagree on what a sale contributes.
/// </summary>
public static class SaleFactProjector
{
    /// <summary>Maps a <c>sale.completed</c> event to the common record.</summary>
    /// <param name="sale">The event.</param>
    /// <returns>The record.</returns>
    public static SaleFactRecord From(SaleCompleted sale) =>
        new(sale.SaleId, sale.TicketNumber, sale.BranchId, sale.RegisterId, sale.CashierId, sale.CustomerId, sale.Currency, sale.CompletedAt, null, sale.Lines, sale.Payments, sale.OfflineOrigin, sale.IssuedAt);

    /// <summary>Maps a <c>sale.voided</c> event to the common record.</summary>
    /// <param name="sale">The event.</param>
    /// <returns>The record.</returns>
    public static SaleFactRecord From(SaleVoided sale) =>
        new(sale.SaleId, sale.TicketNumber, sale.BranchId, sale.RegisterId, sale.CashierId, sale.CustomerId, sale.Currency, sale.CompletedAt ?? sale.VoidedAt, sale.VoidedAt, sale.Lines, sale.Payments, sale.OfflineOrigin, sale.IssuedAt);

    /// <summary>
    /// The rows a sale adds on its day. The day is the one of <see cref="SaleFactRecord.SaleAt"/>: the <c>issued_at</c> of a sale made offline (a late sync
    /// adds to the day it was sold, OFF-04 RN-2), the completion instant of any other. Sales and payments share the day, so they never disagree.
    /// The void rows of <see cref="ToVoid"/> keep that sale day and add the day of <c>voided_at</c>: voids are online-only, so the reversal is always on
    /// the day it happened (<c>basis=accounting_date</c>) and, with <c>basis=sale_date</c>, on the day the sale counted.
    /// </summary>
    /// <param name="sale">The sale.</param>
    /// <param name="calendar">The business calendar that decides the day.</param>
    /// <param name="categoryOf">The category of each variant; variants not listed have no category.</param>
    /// <returns>The sales and payments rows.</returns>
    public static FactSet Project(SaleFactRecord sale, BusinessCalendar calendar, IReadOnlyDictionary<Guid, Guid?> categoryOf)
    {
        var date = calendar.DayOf(sale.SaleAt);
        var rows = new List<SalesDailyFact>();
        foreach (var line in sale.Lines.OrderBy(item => item.LineNo))
        {
            var row = rows.FirstOrDefault(candidate => candidate.VariantId == line.VariantId);
            var contribution = new SalesDailyFact
            {
                Date = date,
                BranchId = sale.BranchId,
                RegisterId = sale.RegisterId,
                CashierId = sale.CashierId,
                VariantId = line.VariantId,
                CategoryId = categoryOf.GetValueOrDefault(line.VariantId) ?? FactKeys.NoCategory,
                Units = line.IsModifier ? 0m : line.Quantity,
                Gross = line.GrossAmount,
                Discounts = line.DiscountAmount + line.DocumentDiscountShare,
                Net = line.NetAmount,
                Tax = line.TaxAmount,
                Total = line.Total,
                Cost = decimal.Round((line.UnitCost ?? 0m) * line.Quantity, 4, MidpointRounding.AwayFromZero),
                VariantSalesCount = line.IsModifier ? 0 : 1,
            };
            if (row is null)
            {
                // A modifier sub-line adds its money and cost to the row of the variant of its parent (it comes after the parent, so the row exists).
                rows.Add(contribution);
            }
            else
            {
                contribution.VariantSalesCount = 0;
                row.Add(contribution);
            }
        }

        if (rows.Count > 0)
        {
            rows[0].SalesCount = 1;
            foreach (var group in rows.GroupBy(row => row.CategoryId))
            {
                group.First().CategorySalesCount = 1;
            }
        }

        var payments = sale.Payments
            .Where(payment => payment.Status is "CAPTURED" or "REFUNDED")
            .GroupBy(payment => payment.MethodId)
            .Select(group => new PaymentDailyFact
            {
                Date = date,
                BranchId = sale.BranchId,
                RegisterId = sale.RegisterId,
                CashierId = sale.CashierId,
                MethodId = group.Key,
                MethodName = group.First().MethodName,
                Amount = group.Sum(payment => payment.Amount),
                Count = group.Count(),
            })
            .ToList();
        return new FactSet(rows, payments);
    }

    /// <summary>The rows a voided sale adds to the void tables.</summary>
    /// <param name="facts">The rows of the sale (see <see cref="Project"/>).</param>
    /// <param name="voidDate">The day of the void in the business time zone.</param>
    /// <returns>The void rows.</returns>
    public static (IReadOnlyList<SalesVoidFact> Sales, IReadOnlyList<PaymentVoidFact> Payments) ToVoid(FactSet facts, DateOnly voidDate) =>
        ([.. facts.Sales.Select(row => SalesVoidFact.From(row, voidDate))], [.. facts.Payments.Select(row => PaymentVoidFact.From(row, voidDate))]);
}
