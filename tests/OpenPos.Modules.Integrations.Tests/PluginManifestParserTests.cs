// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Tests;

public sealed class PluginManifestParserTests
{
    private const string Valid = """
        {
          "id": "co.dian.einvoice", "name": "DIAN", "version": "1.2.3-rc.1", "author": "A", "license": "MIT",
          "core_compat": ">=0.5.0 <1.0.0",
          "permissions": ["reports.sales.read", "reports.sales.read"], "events": ["sale.completed"], "events_path": "/hooks/in",
          "hooks": { "PaymentProvider": { "authorize": { "blocking": true }, "void": false }, "Diagnostics": { "ping": {} } },
          "settings_schema": { "type": "object" }, "ui_extensions": [ { "slot": "settings" } ]
        }
        """;

    private static PluginManifest Parse(string json)
    {
        var parsed = PluginManifestParser.Parse(json);
        Assert.True(parsed.IsSuccess, parsed.IsFailure ? string.Join(", ", parsed.Error.Errors?.Select(error => $"{error.Field}: {error.Message}") ?? []) : string.Empty);
        return parsed.Value;
    }

    private static Error Reject(string json)
    {
        var parsed = PluginManifestParser.Parse(json);
        Assert.True(parsed.IsFailure);
        return parsed.Error;
    }

    [Fact]
    public void Parse_AValidManifest_ReadsEveryField()
    {
        var manifest = Parse(Valid);

        Assert.Equal("co.dian.einvoice", manifest.Id);
        Assert.Equal("1.2.3-rc.1", manifest.Version);
        Assert.Equal(["reports.sales.read"], manifest.Permissions);
        Assert.Equal(["sale.completed"], manifest.Events);
        Assert.Equal("/hooks/in", manifest.EventsPath);
        Assert.True(manifest.FindHook("PaymentProvider", "authorize")!.Blocking);
        Assert.False(manifest.FindHook("PaymentProvider", "void")!.Blocking);
        Assert.False(manifest.FindHook("Diagnostics", "ping")!.Blocking);
        Assert.Null(manifest.FindHook("Diagnostics", "other"));
        Assert.True(manifest.ImplementsContract("Diagnostics"));
        Assert.NotNull(manifest.SettingsSchema);
        Assert.NotNull(manifest.UiExtensions);
    }

    [Fact]
    public void Parse_OptionalFields_HaveDefaults()
    {
        var manifest = Parse("""{ "id": "co.x.y", "name": "n", "version": "1.0.0", "author": "a", "license": "l", "core_compat": "*" }""");

        Assert.Equal("/pos/events", manifest.EventsPath);
        Assert.Empty(manifest.Permissions);
        Assert.Empty(manifest.Events);
        Assert.Empty(manifest.Hooks);
        Assert.Null(manifest.SettingsSchema);
    }

    [Theory]
    [InlineData("id")]
    [InlineData("name")]
    [InlineData("version")]
    [InlineData("author")]
    [InlineData("license")]
    [InlineData("core_compat")]
    public void Parse_AMissingRequiredField_IsRejectedByName(string field)
    {
        var node = JsonNode.Parse(Valid)!.AsObject();
        node.Remove(field);

        var error = Reject(node.ToJsonString());

        Assert.Equal(ErrorCodes.ValidationFailed, error.Code);
        Assert.Contains(error.Errors!, fieldError => fieldError.Field == field);
    }

    [Theory]
    [InlineData("id", "NotReverseDomain")]
    [InlineData("id", "single")]
    [InlineData("version", "1.0")]
    [InlineData("core_compat", "latest")]
    [InlineData("events_path", "no-slash")]
    public void Parse_AnInvalidField_IsRejected(string field, string value)
    {
        var node = JsonNode.Parse(Valid)!.AsObject();
        node[field] = value;

        Assert.Contains(Reject(node.ToJsonString()).Errors!, fieldError => fieldError.Field == field);
    }

    [Fact]
    public void Parse_ATooLongId_IsRejected()
    {
        var node = JsonNode.Parse(Valid)!.AsObject();
        node["id"] = "co." + new string('a', 120);

        Assert.Contains(Reject(node.ToJsonString()).Errors!, fieldError => fieldError.Field == "id");
    }

    [Fact]
    public void Parse_NotJsonOrNotAnObject_IsRejected()
    {
        Assert.Equal(ErrorCodes.ValidationFailed, Reject("{ nope").Code);
        Assert.Equal(ErrorCodes.ValidationFailed, Reject("[]").Code);
    }

    [Fact]
    public void Parse_WrongShapes_AreRejected()
    {
        var node = JsonNode.Parse(Valid)!.AsObject();
        node["permissions"] = "reports.sales.read";
        node["hooks"] = new JsonArray();
        node["settings_schema"] = "x";

        var fields = Reject(node.ToJsonString()).Errors!.Select(error => error.Field).ToList();

        Assert.Contains("permissions", fields);
        Assert.Contains("hooks", fields);
        Assert.Contains("settings_schema", fields);
    }
}
