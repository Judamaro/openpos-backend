// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Domain;

/// <summary>Derives the <c>entity_key</c> that orders the deliveries of one subscription: deliveries with the same key are sent one after the other.</summary>
public static class EntityKeys
{
    private static readonly Dictionary<string, string> PropertyByType = new(StringComparer.Ordinal)
    {
        ["stock.count_posted"] = "count_id",
        ["stock.transfer_dispatched"] = "transfer_id",
        ["stock.transfer_received"] = "transfer_id",
        ["stock.transfer_discrepancy"] = "transfer_id",
        ["stock.adjusted"] = "adjustment_id",
        ["stock.movement_recorded"] = "movement_id",
        ["cash.movement_recorded"] = "movement_id",
        ["price.changed"] = "variant_id",
        ["tax.rate_updated"] = "rate_id",
        ["tax.profile_updated"] = "profile_id",
        ["purchase_receipt.posted"] = "receipt_id",
        ["import.completed"] = "job_id",
        ["export.completed"] = "job_id",
    };

    private static readonly Dictionary<string, string> PropertyByPrefix = new(StringComparer.Ordinal)
    {
        ["purchase_order"] = "order_id",
        ["cash_session"] = "session_id",
        ["modifier_group"] = "group_id",
        ["loyalty"] = "customer_id",
        ["receipt"] = "sale_id",
        ["auth"] = "user_id",
    };

    /// <summary>
    /// The value of the id property of the payload that names the entity (an explicit map by event type or prefix, else <c>&lt;prefix&gt;_id</c>:
    /// <c>sale.completed</c> gives <c>sale_id</c>, <c>purchase_order.approved</c> gives <c>order_id</c>), or the id of the event when the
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
        var property = PropertyByType.GetValueOrDefault(eventType) ?? PropertyByPrefix.GetValueOrDefault(prefix) ?? prefix + "_id";
        try
        {
            using var document = JsonDocument.Parse(payloadJson);
            if (document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty(property, out var value)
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
