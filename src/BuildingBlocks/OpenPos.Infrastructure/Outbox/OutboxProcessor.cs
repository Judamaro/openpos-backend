// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Outbox;

/// <summary>
/// Delivers outbox events to <see cref="IIntegrationEventHandler{TPayload}"/>s. Each event is processed in its own
/// transaction and scope: <c>SELECT ... FOR UPDATE SKIP LOCKED</c> (so replicas never share an event), inbox rows
/// give per-handler idempotency, and a failure rolls the handler effects back and schedules a retry with backoff. Every
/// <see cref="IOutboxEventObserver"/> sees every event (also those without a handler) in that same transaction.
/// </summary>
/// <param name="scopeFactory">Creates the scope (and transaction) of each delivered event.</param>
/// <param name="registry">Resolves wire names to payload types.</param>
/// <param name="options">Batch size and retry settings.</param>
/// <param name="logger">Logger of the processor.</param>
internal sealed class OutboxProcessor(
    IServiceScopeFactory scopeFactory,
    IntegrationEventTypeRegistry registry,
    IOptions<OutboxOptions> options,
    ILogger<OutboxProcessor> logger) : IOutboxProcessor
{
    private static readonly ConcurrentDictionary<Type, object> Invokers = new();

    /// <inheritdoc />
    public async Task<int> ProcessPendingAsync(CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        var processed = 0;
        while (processed < settings.BatchSize && !cancellationToken.IsCancellationRequested)
        {
            var outcome = await ProcessOneAsync(settings, cancellationToken);
            if (outcome == Outcome.None)
            {
                break;
            }

            if (outcome == Outcome.Delivered)
            {
                processed++;
            }
        }

        return processed;
    }

    private async Task<Outcome> ProcessOneAsync(OutboxOptions settings, CancellationToken cancellationToken)
    {
        OutboxRow? row = null;
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var session = scope.ServiceProvider.GetRequiredService<IDbSession>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            await using var transaction = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);

            row = await session.QueryFirstOrDefaultAsync<OutboxRow>(
                """
                SELECT id, type, occurred_at AS OccurredAt, branch_id AS BranchId, actor_id AS ActorId,
                       CAST(payload AS text) AS Payload, schema_version AS SchemaVersion, attempts
                FROM platform.outbox
                WHERE dispatched_at IS NULL
                  AND attempts < @maxAttempts
                  AND (next_attempt_at IS NULL OR next_attempt_at <= now())
                ORDER BY occurred_at, id
                LIMIT 1
                FOR UPDATE SKIP LOCKED
                """,
                new { maxAttempts = settings.MaxAttempts },
                cancellationToken);

            if (row is null)
            {
                return Outcome.None;
            }

            var payloadType = registry.Resolve(row.Type);
            if (payloadType is not null)
            {
                var invoker = (EventInvoker)Invokers.GetOrAdd(
                    payloadType,
                    static eventType => Activator.CreateInstance(typeof(EventInvoker<>).MakeGenericType(eventType))!);
                await invoker.InvokeAsync(scope.ServiceProvider, session, row, cancellationToken);
            }

            var observers = scope.ServiceProvider.GetServices<IOutboxEventObserver>().ToList();
            if (observers.Count > 0)
            {
                var dispatched = new OutboxDispatchedEvent(
                    row.Id,
                    row.Type,
                    new DateTimeOffset(DateTime.SpecifyKind(row.OccurredAt, DateTimeKind.Utc)),
                    row.BranchId,
                    row.ActorId,
                    row.Payload,
                    row.SchemaVersion);
                foreach (var observer in observers)
                {
                    await observer.OnDispatchedAsync(dispatched, cancellationToken);
                }
            }

            await session.ExecuteAsync(
                "UPDATE platform.outbox SET dispatched_at = now(), last_error = NULL WHERE id = @id",
                new { id = row.Id },
                cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return Outcome.Delivered;
        }
        catch (Exception exception) when (row is not null && exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Outbox event {EventId} ({EventType}) failed on attempt {Attempt}", row.Id, row.Type, row.Attempts + 1);
            await RecordFailureAsync(row, exception, settings, cancellationToken);
            return Outcome.Failed;
        }
    }

    private async Task RecordFailureAsync(OutboxRow row, Exception exception, OutboxOptions settings, CancellationToken cancellationToken)
    {
        var attempts = row.Attempts + 1;
        var delaySeconds = Math.Min(
            settings.MaxRetryDelay.TotalSeconds,
            settings.BaseRetryDelay.TotalSeconds * Math.Pow(2, Math.Min(attempts - 1, 16)));

        await using var scope = scopeFactory.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<IDbSession>();
        await session.ExecuteAsync(
            """
            UPDATE platform.outbox
            SET attempts = @attempts,
                last_error = @error,
                next_attempt_at = now() + make_interval(secs => @delay)
            WHERE id = @id AND dispatched_at IS NULL
            """,
            new { id = row.Id, attempts, error = Truncate(exception.ToString(), 4000), delay = delaySeconds },
            cancellationToken);
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];

    private enum Outcome
    {
        None,
        Delivered,
        Failed,
    }

    /// <summary>Projection of a <c>platform.outbox</c> row.</summary>
    /// <param name="Id">Event identifier.</param>
    /// <param name="Type">Wire name of the event.</param>
    /// <param name="OccurredAt">UTC moment at which the event was raised.</param>
    /// <param name="BranchId">Branch the event belongs to, if any.</param>
    /// <param name="ActorId">User that caused the event, if any.</param>
    /// <param name="Payload">JSON payload.</param>
    /// <param name="SchemaVersion">Version of the payload schema.</param>
    /// <param name="Attempts">Delivery attempts made so far.</param>
    internal sealed record OutboxRow(Guid Id, string Type, DateTime OccurredAt, Guid? BranchId, Guid? ActorId, string Payload, int SchemaVersion, int Attempts);

    private abstract class EventInvoker
    {
        public abstract Task InvokeAsync(IServiceProvider services, IDbSession session, OutboxRow row, CancellationToken cancellationToken);
    }

    private sealed class EventInvoker<TPayload> : EventInvoker
        where TPayload : IIntegrationEvent
    {
        public override async Task InvokeAsync(IServiceProvider services, IDbSession session, OutboxRow row, CancellationToken cancellationToken)
        {
            var payload = JsonSerializer.Deserialize<TPayload>(row.Payload, InternalJson.Options)
                ?? throw new InvalidOperationException($"Outbox event {row.Id} has an empty payload.");
            var envelope = new IntegrationEventEnvelope<TPayload>(
                row.Id,
                row.Type,
                new DateTimeOffset(DateTime.SpecifyKind(row.OccurredAt, DateTimeKind.Utc)),
                row.BranchId,
                row.ActorId,
                payload,
                row.SchemaVersion);

            foreach (var handler in services.GetServices<IIntegrationEventHandler<TPayload>>())
            {
                var inserted = await session.ExecuteAsync(
                    "INSERT INTO platform.inbox (event_id, handler, processed_at) VALUES (@eventId, @handler, now()) ON CONFLICT DO NOTHING",
                    new { eventId = row.Id, handler = handler.GetType().FullName },
                    cancellationToken);
                if (inserted == 0)
                {
                    continue; // already processed by this consumer
                }

                await handler.HandleAsync(envelope, cancellationToken);
            }
        }
    }
}
