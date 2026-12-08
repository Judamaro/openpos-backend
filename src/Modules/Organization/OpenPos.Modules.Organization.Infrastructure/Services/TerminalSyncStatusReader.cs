// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Services;

/// <summary>Dapper implementation of <see cref="ITerminalSyncStatusReader"/>.</summary>
/// <param name="session">The shared database session.</param>
internal sealed class TerminalSyncStatusReader(IDbSession session) : ITerminalSyncStatusReader
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<TerminalSyncInfo>> ListActiveAsync(IReadOnlyCollection<Guid>? branchIds, CancellationToken cancellationToken = default)
    {
        var rows = await session.QueryAsync<Row>(
            """
            SELECT t.id AS TerminalId, t.name AS Name, t.register_id AS RegisterId, r.branch_id AS BranchId, t.last_seen_at AS LastSeenAt,
                   t.pending_operations AS PendingOperations, t.oldest_pending_at AS OldestPendingAt
              FROM organization.terminals t
              JOIN organization.registers r ON r.id = t.register_id
             WHERE t.status = 'ACTIVE' AND (@branchIds::uuid[] IS NULL OR r.branch_id = ANY(@branchIds))
             ORDER BY r.branch_id, r.code, t.name, t.id
            """,
            new { branchIds = branchIds?.ToArray() },
            cancellationToken);
        return [.. rows.Select(row => new TerminalSyncInfo(row.TerminalId, row.Name, row.RegisterId, row.BranchId, Utc(row.LastSeenAt), row.PendingOperations, Utc(row.OldestPendingAt)))];
    }

    private static DateTimeOffset? Utc(DateTime? value) => value is { } at ? new DateTimeOffset(DateTime.SpecifyKind(at, DateTimeKind.Utc), TimeSpan.Zero) : null;

    private sealed class Row
    {
        public Guid TerminalId { get; set; }

        public string Name { get; set; } = string.Empty;

        public Guid RegisterId { get; set; }

        public Guid BranchId { get; set; }

        public DateTime? LastSeenAt { get; set; }

        public int PendingOperations { get; set; }

        public DateTime? OldestPendingAt { get; set; }
    }
}
