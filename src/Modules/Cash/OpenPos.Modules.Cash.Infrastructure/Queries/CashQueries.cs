// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Infrastructure.Queries;

internal sealed class MovementRow
{
    public Guid Id { get; set; }

    public Guid SessionId { get; set; }

    public int Number { get; set; }

    public string Type { get; set; } = string.Empty;

    public decimal Amount { get; set; }

    public string ReasonCode { get; set; } = string.Empty;

    public string? Note { get; set; }

    public string? ReferenceType { get; set; }

    public Guid? ReferenceId { get; set; }

    public Guid? ReversesId { get; set; }

    public Guid? ReversedById { get; set; }

    public Guid? AuthorizedBy { get; set; }

    public bool IsAutomatic { get; set; }

    public DateTime CreatedAt { get; set; }

    public Guid? CreatedBy { get; set; }
}

internal sealed class ClosedSessionRaw
{
    public Guid Id { get; set; }

    public long Number { get; set; }

    public Guid RegisterId { get; set; }

    public Guid BranchId { get; set; }

    public Guid OpenedBy { get; set; }

    public DateTime OpenedAt { get; set; }

    public DateTime? ClosedAt { get; set; }

    public decimal ExpectedCash { get; set; }

    public decimal CountedCash { get; set; }

    public decimal CashDifference { get; set; }

    public decimal ClosingTolerance { get; set; }

    public Guid? ApprovedBy { get; set; }

    public string? ClosingNote { get; set; }
}

/// <summary>Dapper reads of the module: the movement list and the closed sessions of the cash reports.</summary>
internal sealed class CashQueries(IDbSession session) : ICashQueries
{
    public async Task<IReadOnlyList<CashMovementDto>> ListMovementsAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var rows = await session.QueryAsync<MovementRow>(
            """
            SELECT m.id, m.session_id, m.number, m.type, m.amount, m.reason_code, m.note, m.reference_type, m.reference_id,
                   m.reverses_id, r.id AS reversed_by_id, m.authorized_by, m.is_automatic, m.created_at, m.created_by
            FROM cash.cash_movements m
            LEFT JOIN cash.cash_movements r ON r.reverses_id = m.id
            WHERE m.session_id = @sessionId
            ORDER BY m.number
            """,
            new { sessionId },
            cancellationToken);

        return
        [
            .. rows.Select(row => new CashMovementDto(
                row.Id,
                row.SessionId,
                row.Number,
                Enum.Parse<MovementType>(row.Type, ignoreCase: true),
                row.Amount,
                row.ReasonCode,
                row.Note,
                row.ReferenceType,
                row.ReferenceId,
                row.ReversesId,
                row.ReversedById,
                row.ReversedById is not null,
                row.AuthorizedBy,
                row.IsAutomatic,
                new DateTimeOffset(DateTime.SpecifyKind(row.CreatedAt, DateTimeKind.Utc), TimeSpan.Zero),
                row.CreatedBy)),
        ];
    }

    public async Task<IReadOnlyList<ClosedSessionRow>> ListClosedSessionsAsync(ClosedSessionFilter filter, CancellationToken cancellationToken)
    {
        var rows = await session.QueryAsync<ClosedSessionRaw>(
            """
            SELECT id, number, register_id, branch_id, opened_by, opened_at, closed_at, expected_cash, counted_cash, cash_difference,
                   closing_tolerance, approved_by, closing_note
            FROM cash.cash_sessions
            WHERE status = 'CLOSED'
              AND opened_at >= @fromUtc AND opened_at < @toUtc
              AND (@branchId::uuid IS NULL OR branch_id = @branchId)
              AND (@registerId::uuid IS NULL OR register_id = @registerId)
              AND (@userId::uuid IS NULL OR opened_by = @userId)
              AND (NOT @onlyOutOfTolerance OR abs(cash_difference) > closing_tolerance)
            ORDER BY opened_at, number
            """,
            new { fromUtc = filter.FromUtc.UtcDateTime, toUtc = filter.ToUtc.UtcDateTime, filter.BranchId, filter.RegisterId, filter.UserId, onlyOutOfTolerance = filter.OnlyOutOfTolerance },
            cancellationToken);

        return
        [
            .. rows.Select(row => new ClosedSessionRow(
                row.Id,
                row.Number,
                row.RegisterId,
                row.BranchId,
                row.OpenedBy,
                row.OpenedAt,
                row.ClosedAt,
                row.ExpectedCash,
                row.CountedCash,
                row.CashDifference,
                row.ClosingTolerance,
                row.ApprovedBy,
                row.ClosingNote)),
        ];
    }
}
