// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Services;

/// <summary>Read side of the sales with Dapper: the search of TIC-03 RN-5 (keyset pagination) and the last sale of a session.</summary>
/// <param name="session">The session.</param>
/// <param name="clock">The clock (the expired flag of a layaway).</param>
internal sealed class SalesQueries(IDbSession session, IClock clock) : ISalesQueries
{
    /// <summary>The sorts of <c>GET /sales</c>; the default is newest first, as before.</summary>
    public static readonly SortDefinition<SummaryRow> Sort = new(
        [
            new("completed_at", "s.completed_at", SortType.Timestamp, row => row.CompletedAt!.Value),
            new("total", "s.total", SortType.Decimal, row => row.Total),
            new("ticket_number", "s.ticket_number", SortType.Text, row => row.TicketNumber!),
        ],
        new("id", "s.id", SortType.Guid, row => row.Id),
        "-completed_at");

    /// <summary>The sorts of <c>GET /sales?status=PARKED</c> (POS-02 RN-6); the default is the most recently parked first.</summary>
    public static readonly SortDefinition<SummaryRow> ParkedSort = new(
        [
            new("parked_at", "s.parked_at", SortType.Timestamp, row => row.ParkedAt!.Value),
            new("total", "s.total", SortType.Decimal, row => row.Total),
        ],
        new("id", "s.id", SortType.Guid, row => row.Id),
        "-parked_at");

    /// <summary>The sorts of <c>GET /sales?status=PARTIALLY_PAID</c> (PAG-03 RN-5); the default is the layaway that expires first.</summary>
    public static readonly SortDefinition<SummaryRow> LayawaySort = new(
        [
            new("expires_at", "s.layaway_expires_at", SortType.Timestamp, row => row.LayawayExpiresAt!.Value),
            new("total", "s.total", SortType.Decimal, row => row.Total),
        ],
        new("id", "s.id", SortType.Guid, row => row.Id),
        "expires_at");

    public async Task<Result<CursorPage<SaleSummaryDto>>> SearchAsync(SaleSearchCriteria criteria, CancellationToken cancellationToken)
    {
        var parked = criteria.Status == SaleStatus.Parked;
        var layaway = criteria.Status is SaleStatus.PartiallyPaid or SaleStatus.Cancelled;
        var limit = PageLimits.Normalize(criteria.Limit);
        Result<SortPlan<SummaryRow>> planned = (parked ? ParkedSort : layaway ? LayawaySort : Sort).Prepare(criteria.Sort, criteria.Cursor);
        if (planned.IsFailure)
        {
            return planned.Error;
        }

        var plan = planned.Value;
        var parameters = new DynamicParameters(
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
                ownerId = criteria.Owner?.UserId,
                ownerSessions = criteria.Owner?.SessionIds.ToArray() ?? [],
                registerId = criteria.RegisterId,
                last4 = string.IsNullOrWhiteSpace(criteria.ReferenceLast4) ? null : criteria.ReferenceLast4.Trim(),
                take = limit + 1,
            });
        parameters.AddDynamicParams(plan.Keyset.Parameters);

        var rows = (await session.QueryAsync<SummaryRow>(
            $"""
            SELECT s.id, s.ticket_number, s.status, s.total, s.currency, s.customer_id, s.cashier_id, s.register_id, s.cash_session_id,
                   s.completed_at, s.voided_at, s.reprint_count, s.parked_label, s.parked_at, s.parked_by, s.paid_total, s.layaway_expires_at, s.sync_applied
              FROM sales.sales s
             WHERE {(parked
                 ? "s.status = 'PARKED'"
                 : layaway
                     ? "s.status IN ('PARTIALLY_PAID', 'CANCELLED')"
                     : "s.ticket_number IS NOT NULL AND s.completed_at IS NOT NULL AND s.status IN ('COMPLETED', 'VOIDED', 'VOID_PENDING_FISCAL')")}
               AND (@registerId::uuid IS NULL OR s.register_id = @registerId)
               AND (@ticket::text IS NULL OR upper(s.ticket_number) = upper(@ticket))
               AND (@from::timestamptz IS NULL OR s.completed_at >= @from)
               AND (@to::timestamptz IS NULL OR s.completed_at < @to)
               AND (@total::numeric IS NULL OR s.total = @total)
               AND (@customerId::uuid IS NULL OR s.customer_id = @customerId)
               AND (@status::text IS NULL OR s.status = @status)
               AND (@branchId::uuid IS NULL OR s.branch_id = @branchId)
               AND (@cashierId::uuid IS NULL OR s.cashier_id = @cashierId)
               AND (@ownerId::uuid IS NULL OR (NOT s.sync_applied AND s.cashier_id = @ownerId) OR (s.sync_applied AND s.cash_session_id = ANY(@ownerSessions)))
               AND (@last4::text IS NULL OR EXISTS (SELECT 1 FROM sales.payments p WHERE p.sale_id = s.id AND (p.last4 = @last4 OR right(p.reference, 4) = @last4)))
               AND {plan.Keyset.Sql}
             ORDER BY {plan.OrderBy}
             LIMIT @take
            """,
            parameters,
            cancellationToken)).ToList();

        var page = rows.Take(limit).ToList();
        var next = rows.Count > limit && page.Count > 0 ? plan.EncodeCursor(page[^1]) : null;
        return Result<CursorPage<SaleSummaryDto>>.Success(new CursorPage<SaleSummaryDto>([.. page.Select(row => row.ToDto(clock.UtcNow))], next));
    }

    public Task<Guid?> GetLastCompletedSaleIdAsync(Guid cashSessionId, CancellationToken cancellationToken) =>
        session.ExecuteScalarAsync<Guid?>(
            "SELECT id FROM sales.sales WHERE cash_session_id = @cashSessionId AND status IN ('COMPLETED', 'VOIDED') AND ticket_number IS NOT NULL ORDER BY completed_at DESC, id DESC LIMIT 1",
            new { cashSessionId },
            cancellationToken);

    internal sealed class SummaryRow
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

        public string? ParkedLabel { get; set; }

        public DateTime? ParkedAt { get; set; }

        public Guid? ParkedBy { get; set; }

        public decimal PaidTotal { get; set; }

        public DateTime? LayawayExpiresAt { get; set; }

        public bool SyncApplied { get; set; }

        public SaleSummaryDto ToDto(DateTimeOffset now) => new(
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
            ReprintCount,
            ParkedLabel,
            ParkedAt is { } parkedAt ? new DateTimeOffset(DateTime.SpecifyKind(parkedAt, DateTimeKind.Utc)) : null,
            ParkedBy,
            Status == "PARTIALLY_PAID" ? PaidTotal : null,
            Status == "PARTIALLY_PAID" ? Math.Max(Total - PaidTotal, 0m) : null,
            LayawayExpiresAt is { } expires ? new DateTimeOffset(DateTime.SpecifyKind(expires, DateTimeKind.Utc)) : null,
            Status == "PARTIALLY_PAID" ? LayawayExpiresAt is { } due && new DateTimeOffset(DateTime.SpecifyKind(due, DateTimeKind.Utc)) < now : null,
            SyncApplied);
    }
}
