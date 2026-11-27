// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Modules.Cash.Application.Abstractions;
using OpenPos.Modules.Cash.Application.Movements;
using OpenPos.Modules.Cash.Application.Reports;
using OpenPos.Modules.Cash.Domain;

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
            .. rows.Select(r => new CashMovementDto(
                r.Id,
                r.SessionId,
                r.Number,
                Enum.Parse<MovementType>(r.Type, ignoreCase: true),
                r.Amount,
                r.ReasonCode,
                r.Note,
                r.ReferenceType,
                r.ReferenceId,
                r.ReversesId,
                r.ReversedById,
                r.ReversedById is not null,
                r.AuthorizedBy,
                r.IsAutomatic,
                new DateTimeOffset(DateTime.SpecifyKind(r.CreatedAt, DateTimeKind.Utc), TimeSpan.Zero),
                r.CreatedBy)),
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
            .. rows.Select(r => new ClosedSessionRow(
                r.Id,
                r.Number,
                r.RegisterId,
                r.BranchId,
                r.OpenedBy,
                r.OpenedAt,
                r.ClosedAt,
                r.ExpectedCash,
                r.CountedCash,
                r.CashDifference,
                r.ClosingTolerance,
                r.ApprovedBy,
                r.ClosingNote)),
        ];
    }
}
