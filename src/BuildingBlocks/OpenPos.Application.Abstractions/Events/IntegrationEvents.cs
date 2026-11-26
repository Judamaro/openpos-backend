// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Application.Abstractions.Events;

/// <summary>Marker of an integration event payload (published through the transactional outbox).</summary>
public interface IIntegrationEvent;

/// <summary>Declares the wire name (<c>sale.completed</c>) and schema version of an integration event payload.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, AllowMultiple = false, Inherited = false)]
public sealed class IntegrationEventTypeAttribute(string type) : Attribute
{
    public string Type { get; } = type;

    public int SchemaVersion { get; init; } = 1;
}

/// <summary>Event envelope of spec 0.3: <c>{ id, type, occurred_at, branch_id, actor_id, payload, schema_version }</c>.</summary>
public sealed record IntegrationEventEnvelope<TPayload>(
    Guid Id,
    string Type,
    DateTimeOffset OccurredAt,
    Guid? BranchId,
    Guid? ActorId,
    TPayload Payload,
    int SchemaVersion)
    where TPayload : IIntegrationEvent;

public interface IEventBus
{
    /// <summary>Writes the event to <c>platform.outbox</c> inside the current transaction. Returns the event id.</summary>
    Task<Guid> PublishAsync<TPayload>(TPayload payload, Guid? branchId = null, CancellationToken cancellationToken = default)
        where TPayload : IIntegrationEvent;
}

/// <summary>Consumer of an integration event. Invoked by the outbox processor at-least-once; the inbox makes it effectively once.</summary>
public interface IIntegrationEventHandler<TPayload>
    where TPayload : IIntegrationEvent
{
    Task HandleAsync(IntegrationEventEnvelope<TPayload> envelope, CancellationToken cancellationToken);
}

public interface IOutboxProcessor
{
    /// <summary>Dispatches pending outbox events once; returns how many were delivered. Used by the worker loop and by tests.</summary>
    Task<int> ProcessPendingAsync(CancellationToken cancellationToken = default);
}
