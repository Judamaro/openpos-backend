// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Json;

/// <summary>Deterministic JSON (object keys sorted ordinally, no whitespace) used for hashing.</summary>
internal static class CanonicalJson
{
    /// <summary>Serializes an object with <see cref="InternalJson"/> and canonicalizes the result.</summary>
    /// <param name="value">The object to serialize, or <see langword="null"/>.</param>
    /// <returns>The canonical JSON text (<c>null</c> for a null value).</returns>
    public static string FromObject(object? value) =>
        value is null ? "null" : Canonicalize(JsonSerializer.SerializeToNode(value, InternalJson.Options));

    /// <summary>Writes a JSON tree with object keys sorted ordinally and no whitespace.</summary>
    /// <param name="node">The tree to canonicalize.</param>
    /// <returns>The canonical JSON text.</returns>
    public static string Canonicalize(JsonNode? node)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            Write(writer, node);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void Write(Utf8JsonWriter writer, JsonNode? node)
    {
        switch (node)
        {
            case null:
                writer.WriteNullValue();
                break;
            case JsonObject jsonObject:
                writer.WriteStartObject();
                foreach (var property in jsonObject.OrderBy(property => property.Key, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Key);
                    Write(writer, property.Value);
                }

                writer.WriteEndObject();
                break;
            case JsonArray array:
                writer.WriteStartArray();
                foreach (var item in array)
                {
                    Write(writer, item);
                }

                writer.WriteEndArray();
                break;
            default:
                node.WriteTo(writer);
                break;
        }
    }
}
