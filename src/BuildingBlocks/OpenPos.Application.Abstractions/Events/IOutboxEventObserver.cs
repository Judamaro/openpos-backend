// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Application.Abstractions.Events;

/// <summary>An outbox event as the processor dispatches it.</summary>
/// <param name="Id">Event identifier.</param>
/// <param name="Type">Wire name of the event.</param>
/// <param name="OccurredAt">Instant the event was raised.</param>
/// <param name="BranchId">Branch the event belongs to, if any.</param>
/// <param name="ActorId">User that caused the event, if any.</param>
/// <param name="Payload">JSON payload as stored in the outbox.</param>
/// <param name="SchemaVersion">Version of the payload schema.</param>
public sealed record OutboxDispatchedEvent(Guid Id, string Type, DateTimeOffset OccurredAt, Guid? BranchId, Guid? ActorId, string Payload, int SchemaVersion);

/// <summary>
/// Sees every event the outbox processor dispatches, also those no handler consumes. It runs inside the transaction that marks the event
/// dispatched: when it throws, the whole dispatch rolls back and the event is retried.
/// </summary>
public interface IOutboxEventObserver
{
    /// <summary>Observes one dispatched event.</summary>
    /// <param name="dispatched">The event.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the event has been observed.</returns>
    Task OnDispatchedAsync(OutboxDispatchedEvent dispatched, CancellationToken cancellationToken);
}
