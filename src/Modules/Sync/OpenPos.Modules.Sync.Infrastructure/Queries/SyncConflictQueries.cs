// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Queries;

/// <summary>Dapper reads of the conflict inbox, and the figures Sync gives to other modules (<see cref="ISyncConflictStats"/>).</summary>
/// <param name="session">The shared database session.</param>
internal sealed class SyncConflictQueries(IDbSession session) : ISyncConflictQueries, ISyncConflictStats
{
    /// <summary>The sorts of <c>GET /sync/conflicts</c>: by the instant the conflict was opened, the newest first by default.</summary>
    public static readonly SortDefinition<ConflictRow> ConflictSort = new(
        [new("created_at", "created_at", SortType.Timestamp, row => row.CreatedAt)],
        new("id", "id", SortType.Guid, row => row.Id),
        "-created_at");

    private const string Sql =
        """
        SELECT id, op_id, kind, entity_type, entity_id, terminal_id, user_id, client_version::text AS client_version, server_version::text AS server_version,
               status, resolution, merge_target_id, note, resolved_by, resolved_at, created_at, pii_redacted_at, version
        FROM sync.sync_conflicts
        """;

    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    /// <inheritdoc />
    public async Task<Result<CursorPage<SyncConflictDto>>> ListAsync(string? status, string? kind, Guid? terminalId, DateTimeOffset now, int limit, string? cursor, string? sort, CancellationToken cancellationToken)
    {
        Result<SortPlan<ConflictRow>> planned = ConflictSort.Prepare(sort, cursor);
        if (planned.IsFailure)
        {
            return planned.Error;
        }

        var plan = planned.Value;
        var parameters = new DynamicParameters(new { status, kind, terminalId, take = limit + 1 });
        parameters.AddDynamicParams(plan.Keyset.Parameters);
        var rows = (await session.QueryAsync<ConflictRow>(
            $"""
            {Sql}
            WHERE (@status::text IS NULL OR status = @status)
              AND (@kind::text IS NULL OR kind = @kind)
              AND (@terminalId::uuid IS NULL OR terminal_id = @terminalId)
              AND {plan.Keyset.Sql}
            ORDER BY {plan.OrderBy}
            LIMIT @take
            """,
            parameters,
            cancellationToken)).ToList();
        var page = rows.Take(limit).ToList();
        var next = rows.Count > limit ? plan.EncodeCursor(page[^1]) : null;
        return new CursorPage<SyncConflictDto>([.. page.Select(row => ToDto(row, now))], next);
    }

    /// <inheritdoc />
    public async Task<SyncConflictDto?> GetAsync(Guid id, DateTimeOffset now, CancellationToken cancellationToken) =>
        await session.QuerySingleOrDefaultAsync<ConflictRow>($"{Sql} WHERE id = @id", new { id }, cancellationToken) is { } row ? ToDto(row, now) : null;

    /// <inheritdoc />
    public async Task<int> CountOverdueAsync(DateTimeOffset now, CancellationToken cancellationToken = default) =>
        await session.ExecuteScalarAsync<int>(
            "SELECT count(*)::int FROM sync.sync_conflicts WHERE status = 'OPEN' AND created_at < @cutoff",
            new { cutoff = (now - SyncLimits.ConflictOverdue).UtcDateTime },
            cancellationToken);

    private static SyncConflictDto ToDto(ConflictRow row, DateTimeOffset now)
    {
        var createdAt = Utc(row.CreatedAt);
        return new SyncConflictDto(
            row.Id,
            row.OpId,
            row.Kind,
            row.EntityType,
            row.EntityId,
            row.TerminalId,
            row.UserId,
            JsonSerializer.Deserialize<JsonElement>(row.ClientVersion),
            JsonSerializer.Deserialize<JsonElement>(row.ServerVersion),
            row.Status,
            row.Resolution,
            row.MergeTargetId,
            row.Note,
            row.ResolvedBy,
            row.ResolvedAt is { } resolvedAt ? Utc(resolvedAt) : null,
            createdAt,
            row.PiiRedactedAt is { } redactedAt ? Utc(redactedAt) : null,
            row.Status == SyncConflict.Open && now - createdAt > SyncLimits.ConflictOverdue,
            row.Version);
    }

    /// <summary>A row of <c>sync.sync_conflicts</c>.</summary>
    internal sealed class ConflictRow
    {
        public Guid Id { get; set; }

        public Guid OpId { get; set; }

        public string Kind { get; set; } = string.Empty;

        public string EntityType { get; set; } = string.Empty;

        public Guid EntityId { get; set; }

        public Guid TerminalId { get; set; }

        public Guid? UserId { get; set; }

        public string ClientVersion { get; set; } = "{}";

        public string ServerVersion { get; set; } = "{}";

        public string Status { get; set; } = string.Empty;

        public string? Resolution { get; set; }

        public Guid? MergeTargetId { get; set; }

        public string? Note { get; set; }

        public Guid? ResolvedBy { get; set; }

        public DateTime? ResolvedAt { get; set; }

        public DateTime CreatedAt { get; set; }

        public DateTime? PiiRedactedAt { get; set; }

        public int Version { get; set; }
    }
}
