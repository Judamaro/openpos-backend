// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Services;

/// <summary>
/// The real <see cref="ISalesSessionSummaryQuery"/> (replaces the null object of Cash): the numbers of the Z report (CAJ-02 RN-7) and of the cash
/// reports (CAJ-03), read straight from the stored sales. COMPLETED sales make up the count, the gross total, the discounts, the taxes by rate and
/// the amount sold per cashier; VOIDED sales of the session are counted apart (they stay in the session they were sold in, whenever they were
/// voided) and the ticket range covers every ticket issued in the session, voided ones included.
/// </summary>
/// <param name="session">The session.</param>
internal sealed class SalesSessionSummaryQuery(IDbSession session) : ISalesSessionSummaryQuery
{
    public async Task<SalesSessionSummary> GetAsync(Guid sessionId, CancellationToken cancellationToken = default) =>
        (await GetManyAsync([sessionId], cancellationToken))[sessionId];

    public async Task<IReadOnlyDictionary<Guid, SalesSessionSummary>> GetManyAsync(IReadOnlyCollection<Guid> sessionIds, CancellationToken cancellationToken = default)
    {
        var ids = sessionIds.Distinct().ToArray();
        var result = ids.ToDictionary(id => id, _ => SalesSessionSummary.Empty);
        if (ids.Length == 0)
        {
            return result;
        }

        var totals = (await session.QueryAsync<TotalsRow>(
            """
            SELECT cash_session_id,
                   count(*) FILTER (WHERE status = 'COMPLETED') AS sales_count,
                   COALESCE(sum(total) FILTER (WHERE status = 'COMPLETED'), 0) AS gross_total,
                   COALESCE(sum(discount_total) FILTER (WHERE status = 'COMPLETED'), 0) AS discounts_total,
                   count(*) FILTER (WHERE status = 'VOIDED') AS voids_count,
                   COALESCE(sum(total) FILTER (WHERE status = 'VOIDED'), 0) AS voids_amount,
                   (array_agg(ticket_number ORDER BY completed_at, id) FILTER (WHERE ticket_number IS NOT NULL))[1] AS first_ticket,
                   (array_agg(ticket_number ORDER BY completed_at DESC, id DESC) FILTER (WHERE ticket_number IS NOT NULL))[1] AS last_ticket
              FROM sales.sales
             WHERE cash_session_id = ANY(@ids) AND status IN ('COMPLETED', 'VOIDED')
             GROUP BY cash_session_id
            """,
            new { ids },
            cancellationToken)).ToDictionary(row => row.CashSessionId);

        var taxes = (await session.QueryAsync<TaxRow>(
            """
            SELECT s.cash_session_id, t.name, t.rate, sum(t.base) AS taxable_base, sum(t.amount) AS tax_amount
              FROM sales.sale_line_taxes t
              JOIN sales.sale_lines l ON l.id = t.sale_line_id
              JOIN sales.sales s ON s.id = l.sale_id
             WHERE s.cash_session_id = ANY(@ids) AND s.status = 'COMPLETED'
             GROUP BY s.cash_session_id, t.name, t.rate
             ORDER BY t.name, t.rate
            """,
            new { ids },
            cancellationToken)).ToLookup(row => row.CashSessionId);

        var cashiers = (await session.QueryAsync<CashierRow>(
            """
            SELECT cash_session_id, cashier_id, count(*) AS sales_count, sum(total) AS amount
              FROM sales.sales
             WHERE cash_session_id = ANY(@ids) AND status = 'COMPLETED'
             GROUP BY cash_session_id, cashier_id
             ORDER BY sum(total) DESC, cashier_id
            """,
            new { ids },
            cancellationToken)).ToLookup(row => row.CashSessionId);

        foreach (var id in ids)
        {
            if (!totals.TryGetValue(id, out var row))
            {
                continue;
            }

            result[id] = new SalesSessionSummary(
                row.SalesCount,
                row.GrossTotal,
                row.DiscountsTotal,
                [.. taxes[id].Select(tax => new SessionTaxLine(tax.Name, tax.Rate, tax.TaxableBase, tax.TaxAmount))],
                row.VoidsCount,
                row.VoidsAmount,
                row.FirstTicket,
                row.LastTicket,
                [.. cashiers[id].Select(cashier => new CashierSales(cashier.CashierId, cashier.SalesCount, cashier.Amount))]);
        }

        return result;
    }

    private sealed class TotalsRow
    {
        public Guid CashSessionId { get; set; }

        public int SalesCount { get; set; }

        public decimal GrossTotal { get; set; }

        public decimal DiscountsTotal { get; set; }

        public int VoidsCount { get; set; }

        public decimal VoidsAmount { get; set; }

        public string? FirstTicket { get; set; }

        public string? LastTicket { get; set; }
    }

    private sealed class TaxRow
    {
        public Guid CashSessionId { get; set; }

        public string Name { get; set; } = string.Empty;

        public decimal Rate { get; set; }

        public decimal TaxableBase { get; set; }

        public decimal TaxAmount { get; set; }
    }

    private sealed class CashierRow
    {
        public Guid CashSessionId { get; set; }

        public Guid CashierId { get; set; }

        public int SalesCount { get; set; }

        public decimal Amount { get; set; }
    }
}
