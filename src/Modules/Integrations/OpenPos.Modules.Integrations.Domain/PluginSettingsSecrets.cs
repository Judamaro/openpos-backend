// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Domain;

/// <summary>
/// The secret fields of a plugin's settings: the top-level properties of the settings schema marked <c>"x-secret": true</c> are never returned (they
/// come back as <c>null</c> with <c>&lt;field&gt;_set: true</c>), and a PUT that omits them (or sends <c>null</c>) keeps the stored value (API-03 RN-7).
/// </summary>
public static class PluginSettingsSecrets
{
    /// <summary>Lists the secret fields of a schema.</summary>
    /// <param name="schemaJson">The settings schema as JSON text, or null.</param>
    /// <returns>The names of the properties marked <c>x-secret</c>.</returns>
    public static IReadOnlySet<string> FieldsOf(string? schemaJson)
    {
        var fields = new HashSet<string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(schemaJson))
        {
            return fields;
        }

        using var document = JsonDocument.Parse(schemaJson);
        if (document.RootElement.ValueKind == JsonValueKind.Object
            && document.RootElement.TryGetProperty("properties", out var properties)
            && properties.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in properties.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.Object && property.Value.TryGetProperty("x-secret", out var flag) && flag.ValueKind == JsonValueKind.True)
                {
                    fields.Add(property.Name);
                }
            }
        }

        return fields;
    }

    /// <summary>Builds the settings that are returned to the client: secret values replaced by <c>null</c> and a <c>&lt;field&gt;_set</c> flag.</summary>
    /// <param name="stored">The stored settings.</param>
    /// <param name="secretFields">The secret fields of the schema.</param>
    /// <returns>A copy that is safe to return.</returns>
    public static JsonObject Mask(JsonObject stored, IReadOnlySet<string> secretFields)
    {
        var masked = (JsonObject)stored.DeepClone();
        foreach (var field in secretFields)
        {
            var isSet = masked.TryGetPropertyValue(field, out var value) && value is not null && !(value is JsonValue text && text.TryGetValue<string>(out var s) && s.Length == 0);
            masked[field] = null;
            masked[field + "_set"] = isSet;
        }

        return masked;
    }

    /// <summary>Prepares a PUT body: drops the <c>&lt;field&gt;_set</c> echoes and fills each omitted (or null) secret field with the stored value.</summary>
    /// <param name="existing">The stored settings, or null when there are none.</param>
    /// <param name="incoming">The settings the client sent.</param>
    /// <param name="secretFields">The secret fields of the schema.</param>
    /// <returns>The settings to validate and store.</returns>
    public static JsonObject Merge(JsonObject? existing, JsonObject incoming, IReadOnlySet<string> secretFields)
    {
        var merged = (JsonObject)incoming.DeepClone();
        foreach (var field in secretFields)
        {
            merged.Remove(field + "_set");
            var sent = merged.TryGetPropertyValue(field, out var value) && value is not null;
            if (!sent)
            {
                merged.Remove(field);
                if (existing is not null && existing.TryGetPropertyValue(field, out var kept) && kept is not null)
                {
                    merged[field] = kept.DeepClone();
                }
            }
        }

        return merged;
    }
}
