// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Collections.Concurrent;
using System.Reflection;
using OpenPos.Application.Abstractions.Events;
using OpenPos.SharedKernel.Events;

namespace OpenPos.Infrastructure.Outbox;

/// <summary>Maps wire names (<c>sale.completed</c>) to payload CLR types. Filled when handlers are registered.</summary>
public sealed class IntegrationEventTypeRegistry
{
    private readonly ConcurrentDictionary<string, Type> _byName = new(StringComparer.Ordinal);

    public void Register(Type payloadType)
    {
        var attribute = payloadType.GetCustomAttribute<IntegrationEventTypeAttribute>()
            ?? throw new InvalidOperationException($"{payloadType.FullName} must be annotated with [IntegrationEventType].");
        if (_byName.TryGetValue(attribute.Type, out var existing) && existing != payloadType)
        {
            throw new InvalidOperationException($"Integration event type '{attribute.Type}' is declared by both {existing.FullName} and {payloadType.FullName}.");
        }

        _byName[attribute.Type] = payloadType;
    }

    public Type? Resolve(string type) => _byName.GetValueOrDefault(type);

    public static IntegrationEventTypeAttribute Describe(Type payloadType) =>
        payloadType.GetCustomAttribute<IntegrationEventTypeAttribute>()
        ?? throw new InvalidOperationException($"{payloadType.FullName} must be annotated with [IntegrationEventType].");
}
