// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Domain;

/// <summary>Derives the <c>entity_key</c> that orders the deliveries of one subscription: deliveries with the same key are sent one after the other.</summary>
public static class EntityKeys
{
    /// <summary>
    /// The value of the <c>&lt;prefix&gt;_id</c> property of the payload (<c>sale.completed</c> gives <c>sale_id</c>), or the id of the event when the
    /// payload has no such property (the event then has no ordering).
    /// </summary>
    /// <param name="eventType">The wire name of the event.</param>
    /// <param name="payloadJson">The JSON payload.</param>
    /// <param name="eventId">The id of the event.</param>
    /// <returns>The entity key.</returns>
    public static string Derive(string eventType, string payloadJson, Guid eventId)
    {
        var dot = eventType.IndexOf('.', StringComparison.Ordinal);
        var prefix = dot > 0 ? eventType[..dot] : eventType;
        try
        {
            using var document = JsonDocument.Parse(payloadJson);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty(prefix + "_id", out var value)
                && value.ValueKind is JsonValueKind.String or JsonValueKind.Number
                && value.ToString() is { Length: > 0 } key)
            {
                return key.Length > 200 ? key[..200] : key;
            }
        }
        catch (JsonException)
        {
            // An unreadable payload has no entity.
        }

        return eventId.ToString();
    }
}
