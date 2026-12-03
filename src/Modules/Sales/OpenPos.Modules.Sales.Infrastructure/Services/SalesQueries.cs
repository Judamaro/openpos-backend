// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Services;

/// <summary>Read side of the sales with Dapper: the search of TIC-03 RN-5 (keyset pagination) and the last sale of a session.</summary>
/// <param name="session">The session.</param>
internal sealed class SalesQueries(IDbSession session) : ISalesQueries
{
    public async Task<Result<CursorPage<SaleSummaryDto>>> SearchAsync(SaleSearchCriteria criteria, CancellationToken cancellationToken)
    {
        var limit = PageLimits.Normalize(criteria.Limit);
        DateTime? afterAt = null;
        Guid? afterId = null;
        if (!string.IsNullOrWhiteSpace(criteria.Cursor))
        {
            if (!CursorCodec.TryDecode<SearchCursor>(criteria.Cursor, out var position))
            {
                return Error.Validation("cursor", "is not valid", "invalid_cursor");
            }

            afterAt = position.At;
            afterId = position.Id;
        }

        var rows = (await session.QueryAsync<SummaryRow>(
            """
            SELECT s.id, s.ticket_number, s.status, s.total, s.currency, s.customer_id, s.cashier_id, s.register_id, s.cash_session_id,
                   s.completed_at, s.voided_at, s.reprint_count
              FROM sales.sales s
             WHERE s.ticket_number IS NOT NULL
               AND s.status IN ('COMPLETED', 'VOIDED', 'VOID_PENDING_FISCAL')
               AND (@ticket::text IS NULL OR upper(s.ticket_number) = upper(@ticket))
               AND (@from::timestamptz IS NULL OR s.completed_at >= @from)
               AND (@to::timestamptz IS NULL OR s.completed_at < @to)
               AND (@total::numeric IS NULL OR s.total = @total)
               AND (@customerId::uuid IS NULL OR s.customer_id = @customerId)
               AND (@status::text IS NULL OR s.status = @status)
               AND (@branchId::uuid IS NULL OR s.branch_id = @branchId)
               AND (@cashierId::uuid IS NULL OR s.cashier_id = @cashierId)
               AND (@last4::text IS NULL OR EXISTS (SELECT 1 FROM sales.payments p WHERE p.sale_id = s.id AND (p.last4 = @last4 OR right(p.reference, 4) = @last4)))
               AND (@afterAt::timestamptz IS NULL OR (s.completed_at, s.id) < (@afterAt, @afterId::uuid))
             ORDER BY s.completed_at DESC, s.id DESC
             LIMIT @take
            """,
            new
            {
                ticket = criteria.TicketNumber?.Trim(),
                from = criteria.From?.UtcDateTime,
                to = criteria.To?.UtcDateTime,
                total = criteria.Total,
                customerId = criteria.CustomerId,
                status = criteria.Status is { } status ? status.ToString().ToUpperInvariant() switch { "PARTIALLYPAID" => "PARTIALLY_PAID", "VOIDPENDINGFISCAL" => "VOID_PENDING_FISCAL", var other => other } : null,
                branchId = criteria.BranchId,
                cashierId = criteria.CashierId,
                last4 = string.IsNullOrWhiteSpace(criteria.ReferenceLast4) ? null : criteria.ReferenceLast4.Trim(),
                afterAt,
                afterId,
                take = limit + 1,
            },
            cancellationToken)).ToList();

        var page = rows.Take(limit).ToList();
        var next = rows.Count > limit && page.Count > 0 && page[^1].CompletedAt is { } lastAt
            ? CursorCodec.Encode(new SearchCursor(DateTime.SpecifyKind(lastAt, DateTimeKind.Utc), page[^1].Id))
            : null;
        return Result<CursorPage<SaleSummaryDto>>.Success(new CursorPage<SaleSummaryDto>([.. page.Select(row => row.ToDto())], next));
    }

    public Task<Guid?> GetLastCompletedSaleIdAsync(Guid cashSessionId, CancellationToken cancellationToken) =>
        session.ExecuteScalarAsync<Guid?>(
            "SELECT id FROM sales.sales WHERE cash_session_id = @cashSessionId AND status IN ('COMPLETED', 'VOIDED') AND ticket_number IS NOT NULL ORDER BY completed_at DESC, id DESC LIMIT 1",
            new { cashSessionId },
            cancellationToken);

    private sealed record SearchCursor(DateTime At, Guid Id);

    private sealed class SummaryRow
    {
        public Guid Id { get; set; }

        public string? TicketNumber { get; set; }

        public string Status { get; set; } = string.Empty;

        public decimal Total { get; set; }

        public string Currency { get; set; } = string.Empty;

        public Guid CustomerId { get; set; }

        public Guid CashierId { get; set; }

        public Guid RegisterId { get; set; }

        public Guid CashSessionId { get; set; }

        public DateTime? CompletedAt { get; set; }

        public DateTime? VoidedAt { get; set; }

        public int ReprintCount { get; set; }

        public SaleSummaryDto ToDto() => new(
            Id,
            TicketNumber,
            Status,
            Total,
            Currency,
            CustomerId,
            CashierId,
            RegisterId,
            CashSessionId,
            CompletedAt is { } completed ? new DateTimeOffset(DateTime.SpecifyKind(completed, DateTimeKind.Utc)) : null,
            VoidedAt is { } voided ? new DateTimeOffset(DateTime.SpecifyKind(voided, DateTimeKind.Utc)) : null,
            ReprintCount);
    }
}
