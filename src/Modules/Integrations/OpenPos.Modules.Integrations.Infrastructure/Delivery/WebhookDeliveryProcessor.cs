// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Delivery;

/// <summary>
/// Sends the due deliveries (API-02 RN-3 to RN-7). A batch is claimed with <c>UPDATE ... SET leased_until ... FOR UPDATE SKIP LOCKED RETURNING</c>
/// so replicas never share a delivery; the HTTP call happens outside any transaction; the result (attempt, retry or DEAD, failure counter, suspension)
/// is recorded in a short transaction of its own. A delivery is not claimed while an earlier one of the same subscription and entity key is unfinished.
/// </summary>
/// <param name="scopeFactory">Creates the scopes (and transactions) of the claim and of each result.</param>
/// <param name="httpClients">Creates the outbound HTTP client.</param>
/// <param name="protector">Decrypts the signing secrets.</param>
/// <param name="clock">The clock.</param>
/// <param name="jitter">The randomness of the retry delays.</param>
/// <param name="logger">Logger of the processor.</param>
internal sealed class WebhookDeliveryProcessor(
    IServiceScopeFactory scopeFactory,
    IHttpClientFactory httpClients,
    ISecretProtector protector,
    IClock clock,
    IJitterSource jitter,
    ILogger<WebhookDeliveryProcessor> logger) : IWebhookDeliveryProcessor
{
    private const int MaxParallelism = 8;

    // A batch is as large as the parallelism so every claimed delivery starts at once: one send (10 s at most) fits inside the lease.
    private const int BatchSize = MaxParallelism;
    private const int MaxBatchesPerPass = 500;
    private static readonly TimeSpan KeyMissingDelay = TimeSpan.FromMinutes(1);

    /// <inheritdoc />
    public async Task<int> ProcessPendingAsync(CancellationToken cancellationToken = default)
    {
        var attempts = 0;
        for (var batch = 0; batch < MaxBatchesPerPass && !cancellationToken.IsCancellationRequested; batch++)
        {
            var claimed = await ClaimAsync(cancellationToken);
            if (claimed.Count == 0)
            {
                break;
            }

            await Parallel.ForEachAsync(
                claimed,
                new ParallelOptions { MaxDegreeOfParallelism = MaxParallelism, CancellationToken = cancellationToken },
                async (delivery, token) =>
                {
                    try
                    {
                        await DeliverAsync(delivery, token);
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        logger.LogError(exception, "Webhook delivery {DeliveryId} failed unexpectedly; it will be retried when its lease expires", delivery.Id);
                    }
                });
            attempts += claimed.Count;
        }

        return attempts;
    }

    private async Task<List<ClaimedDelivery>> ClaimAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        await using var scope = scopeFactory.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<IDbSession>();
        var rows = await session.QueryAsync<ClaimedDelivery>(
            """
            UPDATE integrations.webhook_deliveries delivery
            SET leased_until = @leaseUntil
            FROM (
                SELECT candidate.id
                FROM integrations.webhook_deliveries candidate
                JOIN integrations.webhook_subscriptions subscription ON subscription.id = candidate.subscription_id
                WHERE candidate.status IN ('PENDING', 'RETRYING')
                  AND candidate.next_attempt_at <= @now
                  AND (candidate.leased_until IS NULL OR candidate.leased_until <= @now)
                  AND subscription.status = 'ACTIVE'
                  AND subscription.deleted_at IS NULL
                  AND NOT EXISTS (
                      SELECT 1
                      FROM integrations.webhook_deliveries earlier
                      WHERE earlier.subscription_id = candidate.subscription_id
                        AND earlier.entity_key = candidate.entity_key
                        AND earlier.status IN ('PENDING', 'RETRYING')
                        AND earlier.id <> candidate.id
                        AND (earlier.occurred_at, earlier.event_id, earlier.id) < (candidate.occurred_at, candidate.event_id, candidate.id))
                ORDER BY candidate.next_attempt_at, candidate.id
                LIMIT @batch
                FOR UPDATE OF candidate SKIP LOCKED
            ) picked
            WHERE delivery.id = picked.id
            RETURNING delivery.id, delivery.subscription_id, delivery.event_id, delivery.event_type, delivery.entity_key, delivery.occurred_at,
                      delivery.branch_id, delivery.actor_id, delivery.schema_version, CAST(delivery.payload AS text) AS payload, delivery.attempts,
                      delivery.leased_until
            """,
            new { now = now.UtcDateTime, leaseUntil = TruncateToMicroseconds((now + WebhookLimits.LeaseDuration).UtcDateTime), batch = BatchSize },
            cancellationToken);
        return [.. rows];
    }

    private async Task DeliverAsync(ClaimedDelivery delivery, CancellationToken cancellationToken)
    {
        var subscription = await LoadSubscriptionAsync(delivery.SubscriptionId, cancellationToken);
        if (subscription is null || subscription.Status != "ACTIVE")
        {
            await ReleaseAsync(delivery, cancellationToken);
            return;
        }

        var attempt = delivery.Attempts + 1;
        var startedAt = clock.UtcNow;
        string secret;
        string? previousSecret = null;
        try
        {
            if (!protector.IsConfigured)
            {
                throw new InvalidOperationException("Integrations:SecretsKey is not configured.");
            }

            secret = protector.Unprotect(subscription.SecretEncrypted);
            if (subscription.PreviousSecretEncrypted is not null && subscription.PreviousSecretExpiresAt is { } expires && Utc(expires) > startedAt)
            {
                previousSecret = protector.Unprotect(subscription.PreviousSecretEncrypted);
            }
        }
        catch (InvalidOperationException exception)
        {
            // The delivery waits for a valid key: the problem is recorded but no retry is consumed and the failure counter does not move.
            await RecordHeldAsync(delivery, attempt, startedAt, exception.Message, cancellationToken);
            return;
        }

        var body = WebhookRequestBuilder.BuildBody(
            delivery.EventId,
            delivery.EventType,
            Utc(delivery.OccurredAt),
            delivery.BranchId,
            delivery.ActorId,
            delivery.SchemaVersion,
            delivery.Payload);
        var outcome = await SendAsync(subscription.Url, delivery, body, secret, previousSecret, cancellationToken);
        await RecordResultAsync(delivery, subscription, attempt, startedAt, outcome, cancellationToken);
    }

    private async Task<SubscriptionRow?> LoadSubscriptionAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<IDbSession>();
        return await session.QuerySingleOrDefaultAsync<SubscriptionRow>(
            """
            SELECT id, url, status, secret_encrypted, previous_secret_encrypted, previous_secret_expires_at, owner_plugin_id
            FROM integrations.webhook_subscriptions
            WHERE id = @id AND deleted_at IS NULL
            """,
            new { id },
            cancellationToken);
    }

    private async Task ReleaseAsync(ClaimedDelivery delivery, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<IDbSession>();
        await session.ExecuteAsync("UPDATE integrations.webhook_deliveries SET leased_until = NULL WHERE id = @id AND leased_until = @lease", new { id = delivery.Id, lease = delivery.LeasedUntil }, cancellationToken);
    }

    private async Task<AttemptOutcome> SendAsync(string url, ClaimedDelivery delivery, string body, string secret, string? previousSecret, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(WebhookLimits.RequestTimeout);
        try
        {
            var timestamp = clock.UtcNow.ToUnixTimeSeconds();
            using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new ByteArrayContent(Encoding.UTF8.GetBytes(body)) };
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            request.Headers.TryAddWithoutValidation("X-POS-Event-Id", delivery.EventId.ToString());
            request.Headers.TryAddWithoutValidation("X-POS-Event-Type", delivery.EventType);
            request.Headers.TryAddWithoutValidation("X-POS-Delivery-Id", delivery.Id.ToString());
            request.Headers.TryAddWithoutValidation("X-POS-Timestamp", timestamp.ToString(System.Globalization.CultureInfo.InvariantCulture));
            request.Headers.TryAddWithoutValidation("X-POS-Signature", WebhookSigner.BuildHeader(secret, previousSecret, timestamp, body));

            using var client = httpClients.CreateClient(OutboundHttp.ClientName);
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            var excerpt = await ReadExcerptAsync(response, timeout.Token);
            var code = (int)response.StatusCode;
            var success = code is >= 200 and <= 299;
            return new AttemptOutcome(success, code, (int)stopwatch.ElapsedMilliseconds, excerpt, success ? null : $"HTTP {code}");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new AttemptOutcome(false, null, (int)stopwatch.ElapsedMilliseconds, null, $"Timeout after {WebhookLimits.RequestTimeout.TotalSeconds:0} s");
        }
        catch (HttpRequestException exception)
        {
            var message = exception.InnerException is { } inner && !exception.Message.StartsWith("Blocked", StringComparison.Ordinal) ? $"{exception.Message}: {inner.Message}" : exception.Message;
            return new AttemptOutcome(false, null, (int)stopwatch.ElapsedMilliseconds, null, Truncate(message, 500));
        }
        catch (IOException exception)
        {
            // The connection broke while the body of the response was being read.
            return new AttemptOutcome(false, null, (int)stopwatch.ElapsedMilliseconds, null, Truncate(exception.Message, 500));
        }
    }

    private static async Task<string?> ReadExcerptAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var buffer = new byte[WebhookLimits.ResponseExcerptBytes];
        var read = 0;
        while (read < buffer.Length)
        {
            var count = await stream.ReadAsync(buffer.AsMemory(read), cancellationToken);
            if (count == 0)
            {
                break;
            }

            read += count;
        }

        return read == 0 ? null : Encoding.UTF8.GetString(buffer, 0, read).Replace("\0", string.Empty, StringComparison.Ordinal);
    }

    private async Task RecordHeldAsync(ClaimedDelivery delivery, int attempt, DateTimeOffset startedAt, string error, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<IDbSession>();
        await using var transaction = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().BeginAsync(cancellationToken: cancellationToken);
        var message = Truncate($"SECRETS_KEY_NOT_CONFIGURED: {error}", 1000);
        var updated = await session.ExecuteAsync(
            "UPDATE integrations.webhook_deliveries SET leased_until = NULL, last_error = @error, next_attempt_at = @next WHERE id = @id AND status IN ('PENDING', 'RETRYING') AND leased_until = @lease",
            new { id = delivery.Id, error = message, next = (clock.UtcNow + KeyMissingDelay).UtcDateTime, lease = delivery.LeasedUntil },
            cancellationToken);
        if (updated == 0)
        {
            return; // the claim is no longer ours
        }

        await InsertAttemptAsync(session, delivery.Id, attempt, "FAILED", startedAt, new AttemptOutcome(false, null, 0, null, message), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task RecordResultAsync(ClaimedDelivery delivery, SubscriptionRow subscription, int attempt, DateTimeOffset startedAt, AttemptOutcome outcome, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var status = "RETRYING";
        DateTime? next = null;
        DateTime? completed = null;
        if (outcome.Success)
        {
            status = "SUCCEEDED";
            completed = now.UtcDateTime;
        }
        else if (WebhookRetryPolicy.DelayAfterFailure(attempt, jitter.NextUnit()) is { } delay)
        {
            next = (now + delay).UtcDateTime;
        }
        else
        {
            status = "DEAD";
            completed = now.UtcDateTime;
        }

        await using var scope = scopeFactory.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<IDbSession>();
        await using var transaction = await scope.ServiceProvider.GetRequiredService<IUnitOfWork>().BeginAsync(cancellationToken: cancellationToken);
        var updated = await session.ExecuteAsync(
            """
            UPDATE integrations.webhook_deliveries
            SET status = @status, attempts = @attempt, next_attempt_at = @next, leased_until = NULL,
                last_response_code = @code, last_error = @error, completed_at = @completed
            WHERE id = @id AND status IN ('PENDING', 'RETRYING') AND leased_until = @lease
            """,
            new { id = delivery.Id, status, attempt, next, code = outcome.ResponseCode, error = outcome.Error, completed, lease = delivery.LeasedUntil },
            cancellationToken);
        if (updated == 0)
        {
            return; // cancelled, or claimed again after the lease expired: nothing to record
        }

        await InsertAttemptAsync(session, delivery.Id, attempt, outcome.Success ? "SUCCEEDED" : "FAILED", startedAt, outcome, cancellationToken);
        if (outcome.Success)
        {
            await session.ExecuteAsync(
                "UPDATE integrations.webhook_subscriptions SET consecutive_failures = 0 WHERE id = @id AND consecutive_failures <> 0",
                new { id = subscription.Id },
                cancellationToken);
        }
        else
        {
            var failures = await session.ExecuteScalarAsync<int>(
                "UPDATE integrations.webhook_subscriptions SET consecutive_failures = consecutive_failures + 1 WHERE id = @id RETURNING consecutive_failures",
                new { id = subscription.Id },
                cancellationToken);
            if (failures >= WebhookLimits.SuspendAfterFailures)
            {
                await SuspendAsync(scope.ServiceProvider, session, subscription, failures, outcome.Error, now, cancellationToken);
            }
        }

        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task SuspendAsync(IServiceProvider services, IDbSession session, SubscriptionRow subscription, int failures, string? error, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var suspended = await session.ExecuteAsync(
            "UPDATE integrations.webhook_subscriptions SET status = 'SUSPENDED', version = version + 1, updated_at = @now WHERE id = @id AND status = 'ACTIVE'",
            new { id = subscription.Id, now = now.UtcDateTime },
            cancellationToken);
        if (suspended == 0)
        {
            return;
        }

        await services.GetRequiredService<IAuditLog>().RecordAsync(
            new AuditEntry("integrations.webhook.suspended", "webhook", subscription.Id.ToString(), After: new { consecutive_failures = failures, last_error = error }),
            cancellationToken);
        await services.GetRequiredService<IEventBus>().PublishAsync(new WebhookSuspended(subscription.Id, subscription.Url, failures, error), cancellationToken: cancellationToken);
        if (subscription.OwnerPluginId is { } pluginId)
        {
            // The subscription of a plugin was suspended: the plugin goes to ERROR (API-03 RN-4).
            await PluginFailures.FailAsync(services, session, pluginId, $"its webhook subscription was suspended after {failures} consecutive failures", now, cancellationToken);
        }
    }

    private static Task InsertAttemptAsync(IDbSession session, Guid deliveryId, int attempt, string status, DateTimeOffset startedAt, AttemptOutcome outcome, CancellationToken cancellationToken) =>
        session.ExecuteAsync(
            """
            INSERT INTO integrations.webhook_delivery_attempts (id, delivery_id, attempt, status, started_at, response_code, response_ms, response_excerpt, error)
            VALUES (@id, @deliveryId, @attempt, @status, @startedAt, @code, @ms, @excerpt, @error)
            """,
            new
            {
                id = Guid.CreateVersion7(),
                deliveryId,
                attempt,
                status,
                startedAt = startedAt.UtcDateTime,
                code = outcome.ResponseCode,
                ms = outcome.ResponseMs,
                excerpt = outcome.Excerpt,
                error = outcome.Error,
            },
            cancellationToken);

    private static DateTime TruncateToMicroseconds(DateTime value) => new(value.Ticks - (value.Ticks % 10), DateTimeKind.Utc);

    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];

    private sealed record AttemptOutcome(bool Success, int? ResponseCode, int? ResponseMs, string? Excerpt, string? Error);

    private sealed class ClaimedDelivery
    {
        public Guid Id { get; set; }

        public Guid SubscriptionId { get; set; }

        public Guid EventId { get; set; }

        public string EventType { get; set; } = string.Empty;

        public string EntityKey { get; set; } = string.Empty;

        public DateTime OccurredAt { get; set; }

        public Guid? BranchId { get; set; }

        public Guid? ActorId { get; set; }

        public int SchemaVersion { get; set; }

        public string Payload { get; set; } = "{}";

        public int Attempts { get; set; }

        public DateTime LeasedUntil { get; set; }
    }

    private sealed class SubscriptionRow
    {
        public Guid Id { get; set; }

        public string Url { get; set; } = string.Empty;

        public string Status { get; set; } = string.Empty;

        public string SecretEncrypted { get; set; } = string.Empty;

        public string? PreviousSecretEncrypted { get; set; }

        public DateTime? PreviousSecretExpiresAt { get; set; }

        public string? OwnerPluginId { get; set; }
    }
}
