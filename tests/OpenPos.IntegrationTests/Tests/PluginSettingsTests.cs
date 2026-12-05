// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>API-03: plugin settings validated against the settings_schema, secrets encrypted and masked, optimistic concurrency.</summary>
[Collection(ApiCollection.Name)]
public sealed class PluginSettingsTests(OpenPosFixture fixture) : PluginTestBase(fixture)
{
    private async Task<HttpClient> InstalledAsync()
    {
        var admin = await CreateAdminClientAsync();
        var (registry, sourceId) = await StartRegistryAsync(admin);
        var (hello, baseUrl) = await StartHelloAsync();
        registry.Publish(TestPluginRegistry.Manifest());
        await InstallAsync(admin, InstallBody(sourceId, baseUrl), hello);
        return admin;
    }

    private static string Path_ => $"/api/v1/plugins/{HelloId}/settings";

    [Fact]
    public async Task Put_ValidSettings_AreStoredEncrypted_AndTheSecretIsNeverReturned()
    {
        var admin = await InstalledAsync();

        var saved = await PutSettingsAsync(admin, new { greeting = "hola", retries = 3, api_token = "tok-123" }, await ETagOf(admin, Path_));

        Assert.Equal("hola", saved["greeting"]!.GetValue<string>());
        Assert.Null(saved["api_token"]);
        Assert.True(saved["api_token_set"]!.GetValue<bool>());
        var read = await BodyOfAsync(await admin.GetAsync(Path_));
        Assert.Null(read["api_token"]);
        Assert.True(read["api_token_set"]!.GetValue<bool>());
        Assert.DoesNotContain("tok-123", await ScalarAsync<string>("SELECT settings_encrypted::text FROM integrations.plugins") ?? string.Empty, StringComparison.Ordinal);
        Assert.DoesNotContain("tok-123", await ScalarAsync<string>("SELECT string_agg(after::text, ' ') FROM platform.audit_log") ?? string.Empty, StringComparison.Ordinal);
        Assert.Equal(1, await AuditCountAsync("integrations.plugin.settings_changed"));
    }

    [Fact]
    public async Task Put_OmittingTheSecret_KeepsTheStoredOne_AndSendingANewOneReplacesIt()
    {
        var admin = await InstalledAsync();
        await PutSettingsAsync(admin, new { greeting = "a", api_token = "first" }, await ETagOf(admin, Path_));
        var before = await ScalarAsync<string>("SELECT settings_encrypted::text FROM integrations.plugins");

        await PutSettingsAsync(admin, new { greeting = "b" }, await ETagOf(admin, Path_));
        var kept = await BodyOfAsync(await admin.GetAsync(Path_));
        Assert.True(kept["api_token_set"]!.GetValue<bool>());
        Assert.Equal("b", kept["greeting"]!.GetValue<string>());

        // Sending back what a GET returned (secret null plus the _set echo) is accepted and keeps the secret too.
        await PutSettingsAsync(admin, new { greeting = "c", api_token = (string?)null, api_token_set = true }, await ETagOf(admin, Path_));
        Assert.True((await BodyOfAsync(await admin.GetAsync(Path_)))["api_token_set"]!.GetValue<bool>());

        await PutSettingsAsync(admin, new { greeting = "d", api_token = "second" }, await ETagOf(admin, Path_));
        Assert.NotEqual(before, await ScalarAsync<string>("SELECT settings_encrypted::text FROM integrations.plugins"));
    }

    [Fact]
    public async Task Put_SettingsThatBreakTheSchema_Return422PluginSettingsInvalid_WithTheErrorsByPath()
    {
        var admin = await InstalledAsync();

        var body = await PutSettingsAsync(admin, new { greeting = new string('x', 30), retries = -1, surprise = true }, await ETagOf(admin, Path_), (HttpStatusCode)422);

        Assert.Equal("PLUGIN_SETTINGS_INVALID", body["code"]!.GetValue<string>());
        var fields = body["errors"]!.AsArray().Select(error => error!["field"]!.GetValue<string>()).ToList();
        Assert.Contains(fields, field => field.Contains("greeting", StringComparison.Ordinal));
        Assert.Contains(fields, field => field.Contains("retries", StringComparison.Ordinal));
        Assert.Equal(0, await AuditCountAsync("integrations.plugin.settings_changed"));
    }

    [Fact]
    public async Task Put_WithAStaleOrMissingIfMatch_IsRefused()
    {
        var admin = await InstalledAsync();
        var etag = await ETagOf(admin, Path_);
        await PutSettingsAsync(admin, new { greeting = "one" }, etag);

        Assert.Equal("VERSION_MISMATCH", await ProblemAsync(await CallAsync(admin, HttpMethod.Put, Path_, new { greeting = "two" }, etag), HttpStatusCode.PreconditionFailed));
        Assert.Equal("PRECONDITION_REQUIRED", await ProblemAsync(await CallAsync(admin, HttpMethod.Put, Path_, new { greeting = "two" }), (HttpStatusCode)428));
    }

    [Fact]
    public async Task Settings_OfAnUnknownPlugin_Return404()
    {
        var admin = await InstalledAsync();

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/v1/plugins/co.nothing.here/settings")).StatusCode);
    }
}
