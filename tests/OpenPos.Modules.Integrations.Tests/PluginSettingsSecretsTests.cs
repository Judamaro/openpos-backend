// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Tests;

public sealed class PluginSettingsSecretsTests
{
    private const string Schema = """
        { "type": "object", "properties": {
            "greeting": { "type": "string" },
            "api_token": { "type": "string", "x-secret": true },
            "other": { "type": "string", "x-secret": false } } }
        """;

    private static JsonObject Obj(string json) => (JsonObject)JsonNode.Parse(json)!;

    [Fact]
    public void FieldsOf_ListsThePropertiesMarkedXSecret()
    {
        Assert.Equal(["api_token"], PluginSettingsSecrets.FieldsOf(Schema));
        Assert.Empty(PluginSettingsSecrets.FieldsOf(null));
        Assert.Empty(PluginSettingsSecrets.FieldsOf("{ \"type\": \"object\" }"));
    }

    [Fact]
    public void Mask_ReturnsSecretsAsNullWithTheSetFlag()
    {
        var masked = PluginSettingsSecrets.Mask(Obj("""{ "greeting": "hi", "api_token": "s3cret" }"""), PluginSettingsSecrets.FieldsOf(Schema));

        Assert.Equal("hi", masked["greeting"]!.GetValue<string>());
        Assert.Null(masked["api_token"]);
        Assert.True(masked["api_token_set"]!.GetValue<bool>());
        Assert.DoesNotContain("s3cret", masked.ToJsonString(), StringComparison.Ordinal);
    }

    [Fact]
    public void Mask_AnUnsetSecret_HasTheFlagFalse()
    {
        var masked = PluginSettingsSecrets.Mask(Obj("""{ "greeting": "hi" }"""), PluginSettingsSecrets.FieldsOf(Schema));

        Assert.False(masked["api_token_set"]!.GetValue<bool>());
        Assert.Null(masked["api_token"]);
    }

    [Fact]
    public void Merge_OmittingASecret_KeepsTheStoredOne()
    {
        var merged = PluginSettingsSecrets.Merge(Obj("""{ "greeting": "hi", "api_token": "old" }"""), Obj("""{ "greeting": "hello" }"""), PluginSettingsSecrets.FieldsOf(Schema));

        Assert.Equal("hello", merged["greeting"]!.GetValue<string>());
        Assert.Equal("old", merged["api_token"]!.GetValue<string>());
    }

    [Fact]
    public void Merge_ANullSecretAndTheEchoedFlag_KeepTheStoredOneAndDropTheFlag()
    {
        var merged = PluginSettingsSecrets.Merge(Obj("""{ "api_token": "old" }"""), Obj("""{ "greeting": "x", "api_token": null, "api_token_set": true }"""), PluginSettingsSecrets.FieldsOf(Schema));

        Assert.Equal("old", merged["api_token"]!.GetValue<string>());
        Assert.False(merged.ContainsKey("api_token_set"));
    }

    [Fact]
    public void Merge_ASentSecret_ReplacesTheStoredOne()
    {
        var merged = PluginSettingsSecrets.Merge(Obj("""{ "api_token": "old" }"""), Obj("""{ "api_token": "new" }"""), PluginSettingsSecrets.FieldsOf(Schema));

        Assert.Equal("new", merged["api_token"]!.GetValue<string>());
    }

    [Fact]
    public void Merge_WithNothingStored_LeavesTheSecretOut()
    {
        var merged = PluginSettingsSecrets.Merge(null, Obj("""{ "greeting": "x" }"""), PluginSettingsSecrets.FieldsOf(Schema));

        Assert.False(merged.ContainsKey("api_token"));
    }
}

public sealed class JsonSchemaSettingsValidatorTests
{
    private const string Schema = """
        { "type": "object", "properties": {
            "greeting": { "type": "string", "maxLength": 5 },
            "retries": { "type": "integer", "minimum": 0 },
            "api_token": { "type": "string", "x-secret": true } },
          "required": ["greeting"], "additionalProperties": false }
        """;

    private static IReadOnlyList<FieldError> Validate(string json) => new JsonSchemaSettingsValidator().Validate(Schema, JsonNode.Parse(json)!);

    [Fact]
    public void Validate_ValidSettings_HaveNoErrors() => Assert.Empty(Validate("""{ "greeting": "hi", "retries": 3, "api_token": "x" }"""));

    [Fact]
    public void Validate_ReportsEachProblemByPath()
    {
        var errors = Validate("""{ "greeting": "too long here", "retries": -1 }""");

        Assert.Contains(errors, error => error.Field == "greeting");
        Assert.Contains(errors, error => error.Field == "retries");
    }

    [Fact]
    public void Validate_AMissingRequiredField_IsReported() => Assert.NotEmpty(Validate("""{ "retries": 1 }"""));

    [Fact]
    public void Validate_AnUnknownProperty_IsReported() => Assert.NotEmpty(Validate("""{ "greeting": "x", "surprise": 1 }"""));

    [Fact]
    public void Validate_ABrokenSchema_IsReportedAsAnError()
    {
        var errors = new JsonSchemaSettingsValidator().Validate("{ \"type\": 12 }", JsonNode.Parse("{}")!);

        Assert.NotEmpty(errors);
    }
}
