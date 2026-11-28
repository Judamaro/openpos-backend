// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Outbox;

/// <summary>Maps wire names (<c>sale.completed</c>) to payload CLR types. Filled when handlers are registered.</summary>
internal sealed class IntegrationEventTypeRegistry
{
    private readonly ConcurrentDictionary<string, Type> _byName = new(StringComparer.Ordinal);

    /// <summary>Registers the wire name declared by <see cref="IntegrationEventTypeAttribute"/> on a payload type.</summary>
    /// <param name="payloadType">The integration event payload type.</param>
    /// <exception cref="InvalidOperationException">The type lacks the attribute, or another type already uses the same wire name.</exception>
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

    /// <summary>Finds the payload type of a wire name.</summary>
    /// <param name="type">Wire name, for example <c>sale.completed</c>.</param>
    /// <returns>The payload type, or <see langword="null"/> when no handler registered it.</returns>
    public Type? Resolve(string type) => _byName.GetValueOrDefault(type);

    /// <summary>Reads the <see cref="IntegrationEventTypeAttribute"/> of a payload type.</summary>
    /// <param name="payloadType">The integration event payload type.</param>
    /// <returns>The attribute with the wire name and schema version.</returns>
    /// <exception cref="InvalidOperationException">The type lacks the attribute.</exception>
    public static IntegrationEventTypeAttribute Describe(Type payloadType) =>
        payloadType.GetCustomAttribute<IntegrationEventTypeAttribute>()
        ?? throw new InvalidOperationException($"{payloadType.FullName} must be annotated with [IntegrationEventType].");
}
