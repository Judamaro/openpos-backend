// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Application.Abstractions.Events;

/// <summary>Event envelope of spec 0.3: <c>{ id, type, occurred_at, branch_id, actor_id, payload, schema_version }</c>.</summary>
/// <typeparam name="TPayload">Payload type.</typeparam>
/// <param name="Id">Unique event identifier.</param>
/// <param name="Type">Wire name of the event.</param>
/// <param name="OccurredAt">Instant at which the event was published.</param>
/// <param name="BranchId">Branch the event belongs to, if any.</param>
/// <param name="ActorId">Actor that caused the event, if any.</param>
/// <param name="Payload">Event payload.</param>
/// <param name="SchemaVersion">Schema version of the payload.</param>
public sealed record IntegrationEventEnvelope<TPayload>(
    Guid Id,
    string Type,
    DateTimeOffset OccurredAt,
    Guid? BranchId,
    Guid? ActorId,
    TPayload Payload,
    int SchemaVersion)
    where TPayload : IIntegrationEvent;

/// <summary>Publishes integration events through the transactional outbox.</summary>
public interface IEventBus
{
    /// <summary>Writes the event to <c>platform.outbox</c> inside the current transaction. Returns the event id.</summary>
    /// <typeparam name="TPayload">Payload type.</typeparam>
    /// <param name="payload">Event payload.</param>
    /// <param name="branchId">Branch the event belongs to, if any.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The identifier of the stored event.</returns>
    Task<Guid> PublishAsync<TPayload>(TPayload payload, Guid? branchId = null, CancellationToken cancellationToken = default)
        where TPayload : IIntegrationEvent;
}

/// <summary>Consumer of an integration event. Invoked by the outbox processor at-least-once; the inbox makes it effectively once.</summary>
/// <typeparam name="TPayload">Payload type.</typeparam>
public interface IIntegrationEventHandler<TPayload>
    where TPayload : IIntegrationEvent
{
    /// <summary>Handles one delivered event.</summary>
    /// <param name="envelope">Event envelope.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the event has been handled.</returns>
    Task HandleAsync(IntegrationEventEnvelope<TPayload> envelope, CancellationToken cancellationToken);
}

/// <summary>Drains the transactional outbox.</summary>
public interface IOutboxProcessor
{
    /// <summary>Dispatches pending outbox events once; returns how many were delivered. Used by the worker loop and by tests.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The number of delivered events.</returns>
    Task<int> ProcessPendingAsync(CancellationToken cancellationToken = default);
}
