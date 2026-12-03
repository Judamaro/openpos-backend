// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Audit;

/// <summary>Dapper implementation of <see cref="IAuditReader"/> over <c>platform.audit_log</c> (indexes on <c>created_at</c>, <c>actor_id</c> and the entity) and <c>platform.audit_archives</c>.</summary>
/// <param name="session">The database session.</param>
internal sealed class AuditReader(IDbSession session) : IAuditReader
{
    /// <summary>
    /// The sorts of <c>GET /audit</c>: the hash-chain sequence (default, newest first) or the creation time. Only these two are offered: the table is
    /// partitioned by <c>created_at</c> and the chain is verified in <c>seq</c> order, so other columns would be expensive and meaningless.
    /// </summary>
    public static readonly SortDefinition<Row> Sort = new(
        [new("created_at", "created_at", SortType.Timestamp, row => row.CreatedAt)],
        new("seq", "seq", SortType.Integer, row => row.Seq),
        "-seq");

    private const string Columns =
        "id, seq, created_at, actor_id, authorized_by, terminal_id, branch_id, ip, user_agent, action, entity_type, entity_id, before::text AS before, after::text AS after, request_id, prev_hash, hash";

    private const string Where =
        """
        WHERE (@actorId::uuid IS NULL OR actor_id = @actorId)
          AND (@action::text IS NULL OR action = @action)
          AND (@entityType::text IS NULL OR entity_type = @entityType)
          AND (@entityId::text IS NULL OR entity_id = @entityId)
          AND (@from::timestamptz IS NULL OR created_at >= @from)
          AND (@to::timestamptz IS NULL OR created_at <= @to)
        """;

    /// <inheritdoc />
    public async Task<Result<CursorPage<AuditEntryDto>>> ListAsync(AuditFilter filter, string? sort, string? cursor, int limit, CancellationToken cancellationToken)
    {
        Result<SortPlan<Row>> planned = Sort.Prepare(sort, cursor);
        if (planned.IsFailure)
        {
            return planned.Error;
        }

        var plan = planned.Value;
        var parameters = new DynamicParameters(Parameters(filter, null, limit + 1));
        parameters.AddDynamicParams(plan.Keyset.Parameters);
        var rows = (await session.QueryAsync<Row>(
            $"SELECT {Columns} FROM platform.audit_log {Where} AND {plan.Keyset.Sql} ORDER BY {plan.OrderBy} LIMIT @limit",
            parameters,
            cancellationToken)).ToList();
        var page = rows.Take(limit).ToList();
        return new CursorPage<AuditEntryDto>([.. page.Select(row => row.ToDto())], rows.Count > limit ? plan.EncodeCursor(page[^1]) : null);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AuditEntryDto>> ListForExportAsync(AuditFilter filter, int max, CancellationToken cancellationToken)
    {
        var rows = await session.QueryAsync<Row>(
            $"SELECT {Columns} FROM platform.audit_log {Where} AND (@after::bigint IS NULL OR seq < @after) ORDER BY seq ASC LIMIT @limit",
            Parameters(filter, null, max),
            cancellationToken);
        return [.. rows.Select(row => row.ToDto())];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<AuditArchiveDto>> ListArchivesAsync(CancellationToken cancellationToken)
    {
        var rows = await session.QueryAsync<ArchiveRow>(
            "SELECT id, partition, range_from, range_to, row_count, sha256, signature, created_at FROM platform.audit_archives ORDER BY range_from DESC",
            null,
            cancellationToken);
        return
        [
            .. rows.Select(row => new AuditArchiveDto(
                row.Id,
                row.Partition,
                new DateTimeOffset(DateTime.SpecifyKind(row.RangeFrom, DateTimeKind.Utc)),
                new DateTimeOffset(DateTime.SpecifyKind(row.RangeTo, DateTimeKind.Utc)),
                row.RowCount,
                row.Sha256,
                row.Signature,
                new DateTimeOffset(DateTime.SpecifyKind(row.CreatedAt, DateTimeKind.Utc)))),
        ];
    }

    /// <inheritdoc />
    public async Task<(Guid AssetId, string FileName)?> FindArchiveFileAsync(Guid archiveId, CancellationToken cancellationToken)
    {
        var row = await session.QuerySingleOrDefaultAsync<ArchiveFileRow>(
            "SELECT asset_id, partition FROM platform.audit_archives WHERE id = @archiveId",
            new { archiveId },
            cancellationToken);
        return row is null ? null : (row.AssetId, $"{row.Partition}.jsonl.gz");
    }

    private static object Parameters(AuditFilter filter, long? after, int limit) => new
    {
        actorId = filter.ActorId,
        action = filter.Action,
        entityType = filter.EntityType,
        entityId = filter.EntityId,
        from = filter.From?.UtcDateTime,
        to = filter.To?.UtcDateTime,
        after,
        limit,
    };

    internal sealed class Row
    {
        public Guid Id { get; set; }

        public long Seq { get; set; }

        public DateTime CreatedAt { get; set; }

        public Guid? ActorId { get; set; }

        public Guid? AuthorizedBy { get; set; }

        public Guid? TerminalId { get; set; }

        public Guid? BranchId { get; set; }

        public string? Ip { get; set; }

        public string? UserAgent { get; set; }

        public string Action { get; set; } = string.Empty;

        public string? EntityType { get; set; }

        public string? EntityId { get; set; }

        public string? Before { get; set; }

        public string? After { get; set; }

        public string? RequestId { get; set; }

        public string PrevHash { get; set; } = string.Empty;

        public string Hash { get; set; } = string.Empty;

        public AuditEntryDto ToDto() => new(
            Id,
            Seq,
            new DateTimeOffset(DateTime.SpecifyKind(CreatedAt, DateTimeKind.Utc)),
            ActorId,
            AuthorizedBy,
            TerminalId,
            BranchId,
            Ip,
            UserAgent,
            Action,
            EntityType,
            EntityId,
            Before is null ? null : JsonNode.Parse(Before),
            After is null ? null : JsonNode.Parse(After),
            RequestId,
            PrevHash,
            Hash);
    }

    private sealed class ArchiveRow
    {
        public Guid Id { get; set; }

        public string Partition { get; set; } = string.Empty;

        public DateTime RangeFrom { get; set; }

        public DateTime RangeTo { get; set; }

        public long RowCount { get; set; }

        public string Sha256 { get; set; } = string.Empty;

        public string Signature { get; set; } = string.Empty;

        public DateTime CreatedAt { get; set; }
    }

    private sealed class ArchiveFileRow
    {
        public Guid AssetId { get; set; }

        public string Partition { get; set; } = string.Empty;
    }
}
