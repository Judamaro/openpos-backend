// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text.Json;
using OpenPos.Application.Abstractions.Events;
using OpenPos.SharedKernel.Events;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Application.Abstractions.Security;
using OpenPos.Infrastructure.Json;
using OpenPos.Infrastructure.Persistence;
using OpenPos.SharedKernel.Time;

namespace OpenPos.Infrastructure.Outbox;

/// <summary>Writes integration events to <c>platform.outbox</c> on the session connection, hence inside the current transaction.</summary>
internal sealed class OutboxEventBus(IDbSession session, IClock clock, ICurrentActor actor) : IEventBus
{
    public async Task<Guid> PublishAsync<TPayload>(TPayload payload, Guid? branchId = null, CancellationToken cancellationToken = default)
        where TPayload : IIntegrationEvent
    {
        ArgumentNullException.ThrowIfNull(payload);
        var descriptor = IntegrationEventTypeRegistry.Describe(typeof(TPayload));
        var id = Guid.CreateVersion7();

        await session.ExecuteAsync(
            """
            INSERT INTO platform.outbox (id, type, occurred_at, branch_id, actor_id, payload, schema_version, attempts)
            VALUES (@id, @type, @occurredAt, @branchId, @actorId, CAST(@payload AS jsonb), @schemaVersion, 0)
            """,
            new
            {
                id,
                type = descriptor.Type,
                occurredAt = clock.UtcNow.UtcDateTime,
                branchId = branchId ?? actor.BranchId,
                actorId = actor.UserId,
                payload = JsonSerializer.Serialize(payload, InternalJson.Options),
                schemaVersion = descriptor.SchemaVersion,
            },
            cancellationToken);
        return id;
    }
}
