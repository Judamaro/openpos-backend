// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Delivery;

/// <summary>Builds the body of a webhook request: the event envelope <c>{ id, type, occurred_at, branch_id, actor_id, schema_version, payload }</c> in snake_case.</summary>
internal static class WebhookRequestBuilder
{
    /// <summary>Serializes the envelope; the payload goes in exactly as the outbox stored it.</summary>
    /// <param name="eventId">The event id.</param>
    /// <param name="eventType">The wire name of the event.</param>
    /// <param name="occurredAt">The instant of the event.</param>
    /// <param name="branchId">The branch of the event, if any.</param>
    /// <param name="actorId">The actor of the event, if any.</param>
    /// <param name="schemaVersion">The schema version of the payload.</param>
    /// <param name="payloadJson">The JSON payload.</param>
    /// <returns>The JSON body.</returns>
    public static string BuildBody(Guid eventId, string eventType, DateTimeOffset occurredAt, Guid? branchId, Guid? actorId, int schemaVersion, string payloadJson)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("id", eventId);
            writer.WriteString("type", eventType);
            writer.WriteString("occurred_at", occurredAt.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", System.Globalization.CultureInfo.InvariantCulture));
            WriteNullableGuid(writer, "branch_id", branchId);
            WriteNullableGuid(writer, "actor_id", actorId);
            writer.WriteNumber("schema_version", schemaVersion);
            writer.WritePropertyName("payload");
            writer.WriteRawValue(payloadJson);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteNullableGuid(Utf8JsonWriter writer, string name, Guid? value)
    {
        if (value is { } guid)
        {
            writer.WriteString(name, guid);
        }
        else
        {
            writer.WriteNull(name);
        }
    }
}
