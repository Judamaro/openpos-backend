// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Application;

/// <summary>The JSON options of the payloads and the stored results: snake_case names and upper snake case enums, like the HTTP API.</summary>
public static class SyncJson
{
    /// <summary>Gets the options.</summary>
    public static JsonSerializerOptions Options { get; } = Create();

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            DictionaryKeyPolicy = null,
            DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper));
        return options;
    }

    /// <summary>
    /// The path of the first string of a payload shaped like a card number (PAG-05), or null. The push carries its documents as untyped JSON, which the
    /// <c>SENSITIVE_DATA_REJECTED</c> check of the commands does not walk. A string that is an id (a UUID) is skipped: its dashes would read as digit separators.
    /// The value itself is never returned.
    /// </summary>
    /// <param name="element">The payload.</param>
    /// <param name="path">The path of the element.</param>
    /// <returns>The path of the offending string, or null.</returns>
    internal static string? FindPan(JsonElement element, string path = "")
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.String:
                return !element.TryGetGuid(out _) && SensitiveDataDetector.ContainsPan(element.GetString()) ? path : null;
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    if (FindPan(property.Value, path.Length == 0 ? property.Name : $"{path}.{property.Name}") is { } found)
                    {
                        return found;
                    }
                }

                return null;
            case JsonValueKind.Array:
                var index = 0;
                foreach (var item in element.EnumerateArray())
                {
                    if (FindPan(item, $"{path}[{index++}]") is { } found)
                    {
                        return found;
                    }
                }

                return null;
            default:
                return null;
        }
    }
}
