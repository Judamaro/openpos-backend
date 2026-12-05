// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Domain;

/// <summary>Parses and validates a <c>plugin.json</c> (the table of fields of API-03).</summary>
public static partial class PluginManifestParser
{
    /// <summary>Parses the manifest.</summary>
    /// <param name="json">The manifest bytes exactly as signed.</param>
    /// <returns>The manifest, or VALIDATION_FAILED with a field error for each problem.</returns>
    public static Result<PluginManifest> Parse(ReadOnlySpan<byte> json)
    {
        try
        {
            using var document = JsonDocument.Parse(json.ToArray(), new JsonDocumentOptions { AllowTrailingCommas = false, MaxDepth = 32 });
            return Parse(document.RootElement);
        }
        catch (JsonException exception)
        {
            return Error.Validation("manifest", "is not valid JSON: " + exception.Message, "invalid_json");
        }
    }

    /// <summary>Parses the manifest from its text (the stored copy).</summary>
    /// <param name="json">The manifest JSON.</param>
    /// <returns>The manifest, or VALIDATION_FAILED.</returns>
    public static Result<PluginManifest> Parse(string json) => Parse(Encoding.UTF8.GetBytes(json));

    private static Result<PluginManifest> Parse(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object)
        {
            return Error.Validation("manifest", "must be a JSON object", "invalid");
        }

        var errors = new List<FieldError>();
        var id = Text(root, "id", true, errors);
        if (id is not null && (id.Length > PluginLimits.MaxId || !IdPattern().IsMatch(id)))
        {
            errors.Add(new FieldError("id", "invalid", $"must be a reverse-domain identifier such as co.dian.einvoice, up to {PluginLimits.MaxId} characters"));
        }

        var name = Text(root, "name", true, errors);
        var version = Text(root, "version", true, errors);
        if (version is not null && !SemanticVersion.TryParse(version, out _))
        {
            errors.Add(new FieldError("version", "invalid", "must be a SemVer 2.0 version"));
        }

        var author = Text(root, "author", true, errors);
        var license = Text(root, "license", true, errors);
        var coreCompat = Text(root, "core_compat", true, errors);
        if (coreCompat is not null && !VersionRange.TryParse(coreCompat, out _))
        {
            errors.Add(new FieldError("core_compat", "invalid", "must be a version range such as >=0.5.0 <1.0.0"));
        }

        var homepage = Text(root, "homepage", false, errors);
        var description = Text(root, "description", false, errors);
        var permissions = TextList(root, "permissions", errors);
        var events = TextList(root, "events", errors);
        var eventsPath = Text(root, "events_path", false, errors) ?? PluginLimits.DefaultEventsPath;
        if (!eventsPath.StartsWith('/') || eventsPath.Contains("//", StringComparison.Ordinal) || eventsPath.Contains("..", StringComparison.Ordinal) || eventsPath.Length > 200)
        {
            errors.Add(new FieldError("events_path", "invalid", "must be a path that starts with /"));
        }

        var hooks = ParseHooks(root, errors);
        string? schema = null;
        if (root.TryGetProperty("settings_schema", out var schemaElement) && schemaElement.ValueKind != JsonValueKind.Null)
        {
            if (schemaElement.ValueKind is JsonValueKind.Object or JsonValueKind.True or JsonValueKind.False)
            {
                schema = schemaElement.GetRawText();
            }
            else
            {
                errors.Add(new FieldError("settings_schema", "invalid", "must be a JSON Schema object"));
            }
        }

        string? ui = null;
        if (root.TryGetProperty("ui_extensions", out var uiElement) && uiElement.ValueKind != JsonValueKind.Null)
        {
            if (uiElement.ValueKind == JsonValueKind.Array)
            {
                ui = uiElement.GetRawText();
            }
            else
            {
                errors.Add(new FieldError("ui_extensions", "invalid", "must be a list"));
            }
        }

        if (errors.Count > 0)
        {
            return Error.Validation(errors);
        }

        return new PluginManifest(
            id!,
            name!,
            version!,
            author!,
            license!,
            homepage,
            description,
            coreCompat!,
            permissions,
            events,
            eventsPath,
            hooks,
            schema,
            ui);
    }

    private static string? Text(JsonElement root, string name, bool required, List<FieldError> errors)
    {
        if (!root.TryGetProperty(name, out var element) || element.ValueKind == JsonValueKind.Null)
        {
            if (required)
            {
                errors.Add(new FieldError(name, "required", "is required"));
            }

            return null;
        }

        if (element.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(element.GetString()))
        {
            errors.Add(new FieldError(name, "invalid", "must be a non-empty text"));
            return null;
        }

        var value = element.GetString()!.Trim();
        if (value.Length > 500)
        {
            errors.Add(new FieldError(name, "too_long", "must have at most 500 characters"));
            return null;
        }

        return value;
    }

    private static List<string> TextList(JsonElement root, string name, List<FieldError> errors)
    {
        var values = new List<string>();
        if (!root.TryGetProperty(name, out var element) || element.ValueKind == JsonValueKind.Null)
        {
            return values;
        }

        if (element.ValueKind != JsonValueKind.Array)
        {
            errors.Add(new FieldError(name, "invalid", "must be a list of texts"));
            return values;
        }

        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(item.GetString()))
            {
                errors.Add(new FieldError(name, "invalid", "must be a list of texts"));
                return [];
            }

            values.Add(item.GetString()!.Trim());
        }

        return [.. values.Distinct(StringComparer.Ordinal)];
    }

    private static Dictionary<string, IReadOnlyDictionary<string, HookOperation>> ParseHooks(JsonElement root, List<FieldError> errors)
    {
        var hooks = new Dictionary<string, IReadOnlyDictionary<string, HookOperation>>(StringComparer.Ordinal);
        if (!root.TryGetProperty("hooks", out var element) || element.ValueKind == JsonValueKind.Null)
        {
            return hooks;
        }

        if (element.ValueKind != JsonValueKind.Object)
        {
            errors.Add(new FieldError("hooks", "invalid", "must be an object: contract, then operation, then { \"blocking\": true|false }"));
            return hooks;
        }

        foreach (var contract in element.EnumerateObject())
        {
            if (contract.Value.ValueKind != JsonValueKind.Object)
            {
                errors.Add(new FieldError($"hooks.{contract.Name}", "invalid", "must be an object of operations"));
                continue;
            }

            var operations = new Dictionary<string, HookOperation>(StringComparer.Ordinal);
            foreach (var operation in contract.Value.EnumerateObject())
            {
                switch (operation.Value.ValueKind)
                {
                    case JsonValueKind.True or JsonValueKind.False:
                        operations[operation.Name] = new HookOperation(operation.Value.GetBoolean());
                        break;
                    case JsonValueKind.Object:
                        var blocking = operation.Value.TryGetProperty("blocking", out var flag) && flag.ValueKind == JsonValueKind.True;
                        operations[operation.Name] = new HookOperation(blocking);
                        break;
                    default:
                        errors.Add(new FieldError($"hooks.{contract.Name}.{operation.Name}", "invalid", "must be { \"blocking\": true|false }"));
                        break;
                }
            }

            hooks[contract.Name] = operations;
        }

        return hooks;
    }

    [GeneratedRegex(@"^[a-z0-9]+(\.[a-z0-9-]+)+$")]
    private static partial Regex IdPattern();
}
