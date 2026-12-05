// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Queries;

/// <summary>Dapper reads of the webhook subscriptions and their deliveries.</summary>
/// <param name="session">The shared database session.</param>
internal sealed class WebhookQueries(IDbSession session) : IWebhookQueries
{
    /// <summary>The sorts of <c>GET /webhooks</c>: by creation time (default) or URL.</summary>
    public static readonly SortDefinition<WebhookRow> WebhookSort = new(
        [
            new("created_at", "created_at", SortType.Timestamp, row => row.CreatedAt),
            new("url", "lower(url)", SortType.Text, row => row.Url.ToLowerInvariant()),
        ],
        new("id", "id", SortType.Guid, row => row.Id),
        "created_at");

    /// <summary>The sorts of <c>GET /webhooks/{id}/deliveries</c>: by the instant they were queued, most recent first by default.</summary>
    public static readonly SortDefinition<DeliveryRow> DeliverySort = new(
        [new("created_at", "created_at", SortType.Timestamp, row => row.CreatedAt)],
        new("id", "id", SortType.Guid, row => row.Id),
        "-created_at");

    private const string WebhookSql =
        """
        SELECT id, url, description, event_types, status, consecutive_failures, owner_plugin_id, previous_secret_expires_at, created_at, updated_at, version
        FROM integrations.webhook_subscriptions
        """;

    private const string DeliverySql =
        """
        SELECT id, subscription_id, event_id, event_type, entity_key, occurred_at, status, attempts, next_attempt_at, last_response_code, last_error, completed_at, created_at
        FROM integrations.webhook_deliveries
        """;

    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private static DateTimeOffset? Utc(DateTime? value) => value is { } moment ? Utc(moment) : null;

    /// <inheritdoc />
    public async Task<Result<CursorPage<WebhookDto>>> ListAsync(string? status, int limit, string? cursor, string? sort, CancellationToken cancellationToken)
    {
        Result<SortPlan<WebhookRow>> planned = WebhookSort.Prepare(sort, cursor);
        if (planned.IsFailure)
        {
            return planned.Error;
        }

        var plan = planned.Value;
        var parameters = new DynamicParameters(new { status, take = limit + 1 });
        parameters.AddDynamicParams(plan.Keyset.Parameters);
        var rows = (await session.QueryAsync<WebhookRow>(
            $"""
            {WebhookSql}
            WHERE deleted_at IS NULL AND (@status::text IS NULL OR status = @status) AND {plan.Keyset.Sql}
            ORDER BY {plan.OrderBy}
            LIMIT @take
            """,
            parameters,
            cancellationToken)).ToList();
        var page = rows.Take(limit).ToList();
        var next = rows.Count > limit ? plan.EncodeCursor(page[^1]) : null;
        return new CursorPage<WebhookDto>([.. page.Select(ToDto)], next);
    }

    /// <inheritdoc />
    public async Task<WebhookDto?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        await session.QuerySingleOrDefaultAsync<WebhookRow>($"{WebhookSql} WHERE id = @id AND deleted_at IS NULL", new { id }, cancellationToken) is { } row ? ToDto(row) : null;

    /// <inheritdoc />
    public async Task<Result<CursorPage<WebhookDeliveryDto>>> ListDeliveriesAsync(
        Guid webhookId,
        string? status,
        string? eventType,
        int limit,
        string? cursor,
        string? sort,
        CancellationToken cancellationToken)
    {
        Result<SortPlan<DeliveryRow>> planned = DeliverySort.Prepare(sort, cursor);
        if (planned.IsFailure)
        {
            return planned.Error;
        }

        var plan = planned.Value;
        var parameters = new DynamicParameters(new { webhookId, status, eventType, take = limit + 1 });
        parameters.AddDynamicParams(plan.Keyset.Parameters);
        var rows = (await session.QueryAsync<DeliveryRow>(
            $"""
            {DeliverySql}
            WHERE subscription_id = @webhookId
              AND (@status::text IS NULL OR status = @status)
              AND (@eventType::text IS NULL OR event_type = @eventType)
              AND {plan.Keyset.Sql}
            ORDER BY {plan.OrderBy}
            LIMIT @take
            """,
            parameters,
            cancellationToken)).ToList();
        var page = rows.Take(limit).ToList();
        var next = rows.Count > limit ? plan.EncodeCursor(page[^1]) : null;
        return new CursorPage<WebhookDeliveryDto>(await ToDeliveryDtosAsync(page, cancellationToken), next);
    }

    /// <inheritdoc />
    public async Task<WebhookDeliveryDto?> GetDeliveryAsync(Guid id, CancellationToken cancellationToken)
    {
        var rows = (await session.QueryAsync<DeliveryRow>($"{DeliverySql} WHERE id = @id", new { id }, cancellationToken)).ToList();
        return rows.Count == 0 ? null : (await ToDeliveryDtosAsync(rows, cancellationToken))[0];
    }

    private static WebhookDto ToDto(WebhookRow row) =>
        new(
            row.Id,
            row.Url,
            row.Description,
            row.EventTypes,
            row.Status,
            row.ConsecutiveFailures,
            row.OwnerPluginId,
            Utc(row.PreviousSecretExpiresAt),
            Utc(row.CreatedAt),
            Utc(row.UpdatedAt),
            row.Version);

    private async Task<IReadOnlyList<WebhookDeliveryDto>> ToDeliveryDtosAsync(List<DeliveryRow> rows, CancellationToken cancellationToken)
    {
        if (rows.Count == 0)
        {
            return [];
        }

        var ids = rows.Select(row => row.Id).ToArray();
        var attempts = (await session.QueryAsync<AttemptRow>(
            """
            SELECT delivery_id, attempt, status, started_at, response_code, response_ms, response_excerpt, error
            FROM integrations.webhook_delivery_attempts
            WHERE delivery_id = ANY(@ids)
            ORDER BY attempt, started_at
            """,
            new { ids },
            cancellationToken)).ToLookup(row => row.DeliveryId);
        return
        [
            .. rows.Select(row => new WebhookDeliveryDto(
                row.Id,
                row.SubscriptionId,
                row.EventId,
                row.EventType,
                row.EntityKey,
                Utc(row.OccurredAt),
                row.Status,
                row.Attempts,
                Utc(row.NextAttemptAt),
                row.LastResponseCode,
                row.LastError,
                Utc(row.CompletedAt),
                Utc(row.CreatedAt),
                [.. attempts[row.Id].Select(attempt => new WebhookAttemptDto(attempt.Attempt, attempt.Status, Utc(attempt.StartedAt), attempt.ResponseCode, attempt.ResponseMs, attempt.ResponseExcerpt, attempt.Error))])),
        ];
    }

    internal sealed class WebhookRow
    {
        public Guid Id { get; set; }

        public string Url { get; set; } = string.Empty;

        public string? Description { get; set; }

        public string[] EventTypes { get; set; } = [];

        public string Status { get; set; } = string.Empty;

        public int ConsecutiveFailures { get; set; }

        public string? OwnerPluginId { get; set; }

        public DateTime? PreviousSecretExpiresAt { get; set; }

        public DateTime CreatedAt { get; set; }

        public DateTime UpdatedAt { get; set; }

        public int Version { get; set; }
    }

    internal sealed class DeliveryRow
    {
        public Guid Id { get; set; }

        public Guid SubscriptionId { get; set; }

        public Guid EventId { get; set; }

        public string EventType { get; set; } = string.Empty;

        public string EntityKey { get; set; } = string.Empty;

        public DateTime OccurredAt { get; set; }

        public string Status { get; set; } = string.Empty;

        public int Attempts { get; set; }

        public DateTime? NextAttemptAt { get; set; }

        public int? LastResponseCode { get; set; }

        public string? LastError { get; set; }

        public DateTime? CompletedAt { get; set; }

        public DateTime CreatedAt { get; set; }
    }

    private sealed class AttemptRow
    {
        public Guid DeliveryId { get; set; }

        public int Attempt { get; set; }

        public string Status { get; set; } = string.Empty;

        public DateTime StartedAt { get; set; }

        public int? ResponseCode { get; set; }

        public int? ResponseMs { get; set; }

        public string? ResponseExcerpt { get; set; }

        public string? Error { get; set; }
    }
}
