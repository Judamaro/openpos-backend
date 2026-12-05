// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Services;

/// <summary>Validates the settings of a plugin against its <c>settings_schema</c> with JsonSchema.Net (JSON Schema draft 2020-12). <c>x-secret</c> is an annotation the validator ignores.</summary>
internal sealed class JsonSchemaSettingsValidator : IPluginSettingsValidator
{
    // Draft 2020-12, accepting annotation keywords of its own such as "x-secret".
    private static readonly BuildOptions Options = new() { Dialect = Dialect.Draft202012.With([], allowUnknownKeywords: true) };

    /// <inheritdoc />
    public IReadOnlyList<FieldError> Validate(string schemaJson, JsonNode settings)
    {
        JsonSchema schema;
        try
        {
            schema = JsonSchema.FromText(schemaJson, Options);
        }
        catch (Exception exception) when (exception is JsonException or JsonSchemaException or ArgumentException)
        {
            return [new FieldError("settings", "invalid_schema", "the settings schema of the plugin is not a valid JSON Schema: " + exception.Message)];
        }

        var results = schema.Evaluate(JsonSerializer.SerializeToElement(settings), new EvaluationOptions { OutputFormat = OutputFormat.List });
        if (results.IsValid)
        {
            return [];
        }

        var errors = new List<FieldError>();
        foreach (var detail in (results.Details ?? []).Where(detail => !detail.IsValid && detail.Errors is { Count: > 0 }))
        {
            var path = detail.InstanceLocation.ToString().TrimStart('/').Replace('/', '.');
            foreach (var (keyword, message) in detail.Errors!)
            {
                errors.Add(new FieldError(path.Length == 0 ? "settings" : path, keyword, message));
            }
        }

        return errors.Count == 0 ? [new FieldError("settings", "invalid", "the settings do not satisfy the settings schema")] : errors;
    }
}
