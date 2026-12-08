// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Services;

/// <summary>
/// Reads sales with their lines and payments in keyset batches (the connection of a session cannot run two readers at once, so nothing is streamed
/// unbuffered). Shared by <see cref="SalesFactsSource"/> and <see cref="CustomerSalesQuery"/>.
/// </summary>
/// <param name="session">The session.</param>
internal sealed class SaleFactReader(IDbSession session)
{
    private const int BatchSize = 500;

    /// <summary>Streams the sales whose <paramref name="timeColumn"/> falls in <c>[fromUtc, toUtc)</c>, oldest first.</summary>
    /// <param name="timeColumn"><c>completed_at</c>, <c>voided_at</c> or <c>sale_at</c> (the day a sale counts on in the reports: <c>issued_at</c> for an offline sale, <c>completed_at</c> otherwise); a whitelisted constant, never user input.</param>
    /// <param name="fromUtc">Inclusive start.</param>
    /// <param name="toUtc">Exclusive end.</param>
    /// <param name="branchIds">Branch filter, or null.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The sales.</returns>
    public async IAsyncEnumerable<SaleFactRecord> StreamAsync(
        string timeColumn,
        DateTimeOffset fromUtc,
        DateTimeOffset toUtc,
        IReadOnlyCollection<Guid>? branchIds,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var time = timeColumn switch
        {
            "completed_at" => "s.completed_at",
            "voided_at" => "s.voided_at",
            "sale_at" => "(CASE WHEN s.offline_origin THEN s.issued_at ELSE s.completed_at END)",
            _ => throw new ArgumentOutOfRangeException(nameof(timeColumn)),
        };

        DateTime? afterAt = null;
        Guid? afterId = null;
        while (true)
        {
            var headers = (await session.QueryAsync<Header>(
                $"""
                SELECT s.id AS Id, s.ticket_number AS TicketNumber, s.branch_id AS BranchId, s.register_id AS RegisterId, s.cashier_id AS CashierId,
                       s.customer_id AS CustomerId, s.currency AS Currency, s.completed_at AS CompletedAt, s.voided_at AS VoidedAt, s.offline_origin AS OfflineOrigin, s.issued_at AS IssuedAt, {time} AS SortAt
                  FROM sales.sales s
                 WHERE {time} >= @from AND {time} < @to
                   AND s.status IN ('COMPLETED', 'VOIDED', 'VOID_PENDING_FISCAL')
                   AND s.ticket_number IS NOT NULL
                   AND (@branchIds::uuid[] IS NULL OR s.branch_id = ANY(@branchIds))
                   AND (@afterAt::timestamptz IS NULL OR ({time}, s.id) > (@afterAt, @afterId::uuid))
                 ORDER BY {time}, s.id
                 LIMIT @take
                """,
                new { from = fromUtc.UtcDateTime, to = toUtc.UtcDateTime, branchIds = branchIds?.ToArray(), afterAt, afterId, take = BatchSize },
                cancellationToken)).ToList();
            if (headers.Count == 0)
            {
                yield break;
            }

            var ids = headers.Select(header => header.Id).ToArray();
            var lines = (await session.QueryAsync<LineRow>(
                """
                SELECT id AS LineId, sale_id AS SaleId, line_no AS LineNo, variant_id AS VariantId, sku_snapshot AS Sku, name_snapshot AS Name, quantity AS Quantity,
                       unit_price AS UnitPrice, unit_cost_snapshot AS UnitCost, gross_amount AS GrossAmount, discount_amount AS DiscountAmount,
                       document_discount_share AS DocumentDiscountShare, net_amount AS NetAmount, tax_amount AS TaxAmount, total AS Total,
                       is_modifier AS IsModifier, parent_line_id AS ParentLineId
                  FROM sales.sale_lines WHERE sale_id = ANY(@ids) ORDER BY sale_id, line_no
                """,
                new { ids },
                cancellationToken)).ToLookup(line => line.SaleId);
            var payments = (await session.QueryAsync<PaymentRow>(
                """
                SELECT id AS PaymentId, sale_id AS SaleId, method_id AS MethodId, method_code AS MethodCode, method_name AS MethodName, kind_snapshot AS Kind,
                       amount AS Amount, tendered_amount AS TenderedAmount, change_amount AS ChangeAmount, reference AS Reference, status AS Status
                  FROM sales.payments WHERE sale_id = ANY(@ids) ORDER BY sale_id, position
                """,
                new { ids },
                cancellationToken)).ToLookup(payment => payment.SaleId);

            foreach (var header in headers)
            {
                yield return new SaleFactRecord(
                    header.Id,
                    header.TicketNumber ?? string.Empty,
                    header.BranchId,
                    header.RegisterId,
                    header.CashierId,
                    header.CustomerId,
                    header.Currency,
                    Utc(header.CompletedAt!.Value),
                    header.VoidedAt is { } voided ? Utc(voided) : null,
                    [.. ToEvents(lines[header.Id].ToList())],
                    [.. payments[header.Id].Select(payment => payment.ToEvent())],
                    header.OfflineOrigin,
                    Utc(header.IssuedAt));
            }

            if (headers.Count < BatchSize)
            {
                yield break;
            }

            afterAt = DateTime.SpecifyKind(headers[^1].SortAt, DateTimeKind.Utc);
            afterId = headers[^1].Id;
        }
    }

    private static IEnumerable<SaleCompletedLine> ToEvents(List<LineRow> rows)
    {
        var numbers = rows.ToDictionary(row => row.LineId, row => row.LineNo);
        return rows.Select(row => row.ToEvent(row.ParentLineId is { } parent && numbers.TryGetValue(parent, out var number) ? number : null));
    }

    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc), TimeSpan.Zero);

    private sealed class Header
    {
        public Guid Id { get; set; }

        public string? TicketNumber { get; set; }

        public Guid BranchId { get; set; }

        public Guid RegisterId { get; set; }

        public Guid CashierId { get; set; }

        public Guid CustomerId { get; set; }

        public string Currency { get; set; } = string.Empty;

        public DateTime? CompletedAt { get; set; }

        public DateTime? VoidedAt { get; set; }

        public bool OfflineOrigin { get; set; }

        public DateTime IssuedAt { get; set; }

        public DateTime SortAt { get; set; }
    }

    private sealed class LineRow
    {
        public Guid LineId { get; set; }

        public Guid SaleId { get; set; }

        public int LineNo { get; set; }

        public Guid VariantId { get; set; }

        public string Sku { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public decimal Quantity { get; set; }

        public decimal UnitPrice { get; set; }

        public decimal? UnitCost { get; set; }

        public decimal GrossAmount { get; set; }

        public decimal DiscountAmount { get; set; }

        public decimal DocumentDiscountShare { get; set; }

        public decimal NetAmount { get; set; }

        public decimal TaxAmount { get; set; }

        public decimal Total { get; set; }

        public bool IsModifier { get; set; }

        public Guid? ParentLineId { get; set; }

        public SaleCompletedLine ToEvent(int? parentLineNo) => new(
            LineId, LineNo, VariantId, Sku, Name, Quantity, UnitPrice, UnitCost, GrossAmount, DiscountAmount, DocumentDiscountShare, NetAmount, TaxAmount, Total, [], IsModifier, parentLineNo);
    }

    private sealed class PaymentRow
    {
        public Guid PaymentId { get; set; }

        public Guid SaleId { get; set; }

        public Guid MethodId { get; set; }

        public string MethodCode { get; set; } = string.Empty;

        public string MethodName { get; set; } = string.Empty;

        public string Kind { get; set; } = string.Empty;

        public decimal Amount { get; set; }

        public decimal? TenderedAmount { get; set; }

        public decimal ChangeAmount { get; set; }

        public string? Reference { get; set; }

        public string Status { get; set; } = string.Empty;

        public SaleCompletedPayment ToEvent() => new(PaymentId, MethodId, MethodCode, MethodName, Kind, Amount, TenderedAmount, ChangeAmount, Reference, Status);
    }
}
