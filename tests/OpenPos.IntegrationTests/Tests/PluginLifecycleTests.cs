// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>API-03: enable, disable, upgrade, uninstall, purge, ping, the ownership guard on /webhooks and the plugin ERROR state.</summary>
[Collection(ApiCollection.Name)]
public sealed class PluginLifecycleTests(OpenPosFixture fixture) : PluginTestBase(fixture)
{
    private const string Unreachable = "http://127.0.0.1:9/plugin";

    private async Task<(HttpClient Admin, TestPluginRegistry Registry, Guid SourceId, HelloPluginState Hello, string BaseUrl, JsonNode Installed)> InstalledAsync(Action<TestPluginRegistry>? prepare = null)
    {
        var admin = await CreateAdminClientAsync();
        var (registry, sourceId) = await StartRegistryAsync(admin);
        var (hello, baseUrl) = await StartHelloAsync();
        registry.Publish(TestPluginRegistry.Manifest());
        prepare?.Invoke(registry);
        var installed = await InstallAsync(admin, InstallBody(sourceId, baseUrl), hello);
        return (admin, registry, sourceId, hello, baseUrl, installed);
    }

    [Fact]
    public async Task Ping_AnActivePlugin_ReturnsOkWithItsAnswerAndLatency()
    {
        var (admin, _, _, hello, _, _) = await InstalledAsync();

        var ping = await BodyOfAsync(await CallAsync(admin, HttpMethod.Post, $"/api/v1/plugins/{HelloId}/ping"));

        Assert.Equal("OK", ping["status"]!.GetValue<string>());
        Assert.Equal(200, ping["status_code"]!.GetValue<int>());
        Assert.NotNull(ping["response"]);
        Assert.Contains(hello.Received, request => request is { Kind: "hook", Type: "Diagnostics.ping" });
    }

    [Fact]
    public async Task Ping_APluginThatAnswersTooSlowly_TimesOutAfterAboutThreeSeconds_WithoutBreakingThePlugin()
    {
        var (admin, _, _, hello, _, _) = await InstalledAsync();
        hello.PingDelay = TimeSpan.FromSeconds(6);
        var started = DateTimeOffset.UtcNow;

        var ping = await BodyOfAsync(await CallAsync(admin, HttpMethod.Post, $"/api/v1/plugins/{HelloId}/ping"));

        var elapsed = DateTimeOffset.UtcNow - started;
        Assert.Equal("TIMEOUT", ping["status"]!.GetValue<string>());
        Assert.InRange(elapsed.TotalSeconds, 2.5, 5.5);
        Assert.Equal("ACTIVE", await StatusOf(admin));
    }

    [Fact]
    public async Task Ping_APluginThatIsNotActive_Returns409InvalidState()
    {
        var (admin, _, _, _, _, _) = await InstalledAsync();
        Assert.Equal(HttpStatusCode.OK, (await CallAsync(admin, HttpMethod.Post, $"/api/v1/plugins/{HelloId}/disable")).StatusCode);

        Assert.Equal("INVALID_STATE", await ProblemAsync(await CallAsync(admin, HttpMethod.Post, $"/api/v1/plugins/{HelloId}/ping"), HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task DisableAndEnable_TheKeyGets401WhileDisabledAndTheSubscriptionStopsAndResumes()
    {
        var (admin, _, _, hello, _, installed) = await InstalledAsync();
        var plugin = ApiKeyClient(installed["api_key"]!.GetValue<string>());
        Assert.NotEqual(HttpStatusCode.Unauthorized, (await plugin.GetAsync("/api/v1/plugins")).StatusCode);

        var disabled = await BodyOfAsync(await CallAsync(admin, HttpMethod.Post, $"/api/v1/plugins/{HelloId}/disable"));

        Assert.Equal("DISABLED", disabled["status"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.Unauthorized, (await plugin.GetAsync("/api/v1/plugins")).StatusCode);
        Assert.Equal("DISABLED", await SubscriptionStatusAsync());
        Assert.Equal(1, await AuditCountAsync("integrations.plugin.disabled"));

        var till = await OpenTillAsync();
        await CompleteAsync(till.Client, await SaleOfAsync(till.Client, await PlainProductAsync("Agua", "3000.0000")), CashPayment("3000.0000", "3000.0000"));
        await DrainAsync();
        Assert.DoesNotContain(hello.Received, request => request.Kind == "event");

        var enabled = await BodyOfAsync(await CallAsync(admin, HttpMethod.Post, $"/api/v1/plugins/{HelloId}/enable"));

        Assert.Equal("ACTIVE", enabled["status"]!.GetValue<string>());
        Assert.NotEqual(HttpStatusCode.Unauthorized, (await plugin.GetAsync("/api/v1/plugins")).StatusCode);
        Assert.Equal("ACTIVE", await SubscriptionStatusAsync());
        Assert.Equal(1, await AuditCountAsync("integrations.plugin.enabled"));
        Assert.Contains(hello.Received, request => request is { Kind: "lifecycle", Type: "disabled" });
        Assert.Contains(hello.Received, request => request is { Kind: "lifecycle", Type: "enabled" });
    }

    [Fact]
    public async Task Upgrade_AddingAPermission_RequiresApprovingExactlyTheNewSet_AndTheRoleFollows()
    {
        var (admin, _, _, hello, _, _) = await InstalledAsync(registry => registry.Publish(TestPluginRegistry.Manifest(version: "1.1.0", permissions: ["reports.sales.read", "catalog.read"])));

        var notApproved = await CallAsync(admin, HttpMethod.Post, $"/api/v1/plugins/{HelloId}/upgrade", new { version = "1.1.0", approved_permissions = new[] { "reports.sales.read" } });
        var body = await BodyOfAsync(notApproved, HttpStatusCode.BadRequest);
        Assert.Contains(body["errors"]!.AsArray(), error => error!["code"]!.GetValue<string>() == "missing_permission");
        Assert.Equal(["reports.sales.read"], await RolePermissionsAsync());
        Assert.Equal("1.0.0", (await GetPluginAsync(admin))["installed_version"]!.GetValue<string>());

        var upgraded = await BodyOfAsync(await CallAsync(admin, HttpMethod.Post, $"/api/v1/plugins/{HelloId}/upgrade", new { version = "1.1.0", approved_permissions = new[] { "reports.sales.read", "catalog.read" } }));

        Assert.Equal("1.1.0", upgraded["installed_version"]!.GetValue<string>());
        Assert.Equal(["catalog.read", "reports.sales.read"], await RolePermissionsAsync());
        Assert.Equal(1, await AuditCountAsync("integrations.plugin.upgraded"));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'plugin.upgraded'"));
        Assert.Contains(hello.Received, request => request is { Kind: "lifecycle", Type: "upgraded" });
    }

    [Fact]
    public async Task Upgrade_ToAVersionWhoseSchemaRejectsTheStoredSettings_Returns422PluginSettingsInvalid_AndChangesNothing()
    {
        const string strict = """{ "type": "object", "properties": { "greeting": { "type": "string" }, "region": { "type": "string" } }, "required": ["greeting", "region"] }""";
        var (admin, _, _, _, _, _) = await InstalledAsync(registry => registry.Publish(TestPluginRegistry.Manifest(version: "2.0.0", settingsSchema: strict)));
        await PutSettingsAsync(admin, new { greeting = "hello" }, await ETagOf(admin, $"/api/v1/plugins/{HelloId}/settings"));

        var response = await CallAsync(admin, HttpMethod.Post, $"/api/v1/plugins/{HelloId}/upgrade", new { version = "2.0.0", approved_permissions = new[] { "reports.sales.read" } });

        Assert.Equal("PLUGIN_SETTINGS_INVALID", await ProblemAsync(response, (HttpStatusCode)422));
        Assert.Equal("1.0.0", (await GetPluginAsync(admin))["installed_version"]!.GetValue<string>());
    }

    [Fact]
    public async Task Uninstall_RevokesTheKeyDisablesTheAccountAndDeletesTheSubscription_AndReinstallingRecoversTheSettings()
    {
        var (admin, _, sourceId, hello, baseUrl, installed) = await InstalledAsync();
        await PutSettingsAsync(admin, new { greeting = "hola", api_token = "s3cret" }, await ETagOf(admin, $"/api/v1/plugins/{HelloId}/settings"));
        var plugin = ApiKeyClient(installed["api_key"]!.GetValue<string>());

        var removed = await CallAsync(admin, HttpMethod.Delete, $"/api/v1/plugins/{HelloId}");

        Assert.True(removed.IsSuccessStatusCode, removed.StatusCode.ToString());
        Assert.Equal("UNINSTALLED", await StatusOf(admin));
        Assert.Equal(HttpStatusCode.Unauthorized, (await plugin.GetAsync("/api/v1/plugins")).StatusCode);
        Assert.Null(await SubscriptionStatusAsync());
        Assert.Equal(1, await AuditCountAsync("integrations.plugin.uninstalled"));
        Assert.Contains(hello.Received, request => request is { Kind: "lifecycle", Type: "uninstalled" });

        var reinstalled = await InstallAsync(admin, InstallBody(sourceId, baseUrl), hello);

        Assert.Equal("ACTIVE", reinstalled["status"]!.GetValue<string>());
        Assert.NotEqual(installed["api_key"]!.GetValue<string>(), reinstalled["api_key"]!.GetValue<string>());
        var settings = await BodyOfAsync(await admin.GetAsync($"/api/v1/plugins/{HelloId}/settings"));
        Assert.Equal("hola", settings["greeting"]!.GetValue<string>());
        Assert.True(settings["api_token_set"]!.GetValue<bool>());
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM identity.users WHERE username = @name", ("name", "plugin:" + HelloId)));
    }

    [Fact]
    public async Task Reinstall_OfAVersionWhoseSchemaRejectsTheKeptSettings_Returns422PluginSettingsInvalid_AndStaysUninstalled()
    {
        const string strict = """{ "type": "object", "properties": { "greeting": { "type": "string" }, "region": { "type": "string" } }, "required": ["greeting", "region"] }""";
        var (admin, _, sourceId, _, baseUrl, _) = await InstalledAsync(registry => registry.Publish(TestPluginRegistry.Manifest(version: "2.0.0", settingsSchema: strict)));
        await PutSettingsAsync(admin, new { greeting = "hello" }, await ETagOf(admin, $"/api/v1/plugins/{HelloId}/settings"));
        Assert.True((await CallAsync(admin, HttpMethod.Delete, $"/api/v1/plugins/{HelloId}")).IsSuccessStatusCode);

        var response = await TryInstallAsync(admin, InstallBody(sourceId, baseUrl, version: "2.0.0"));

        Assert.Equal("PLUGIN_SETTINGS_INVALID", await ProblemAsync(response, (HttpStatusCode)422));
        Assert.Equal("UNINSTALLED", await StatusOf(admin));
    }

    [Fact]
    public async Task Upgrade_ToAVersionThatNoLongerMarksAFieldSecret_DropsItsStoredValue()
    {
        const string open = """{ "type": "object", "properties": { "greeting": { "type": "string" }, "api_token": { "type": "string" } }, "required": ["greeting"] }""";
        var (admin, _, _, _, _, _) = await InstalledAsync(registry => registry.Publish(TestPluginRegistry.Manifest(version: "2.0.0", settingsSchema: open)));
        await PutSettingsAsync(admin, new { greeting = "hola", api_token = "s3cret" }, await ETagOf(admin, $"/api/v1/plugins/{HelloId}/settings"));

        var upgrade = await CallAsync(admin, HttpMethod.Post, $"/api/v1/plugins/{HelloId}/upgrade", new { version = "2.0.0", approved_permissions = new[] { "reports.sales.read" } });

        Assert.True(upgrade.IsSuccessStatusCode, upgrade.StatusCode.ToString());
        var settings = await BodyOfAsync(await admin.GetAsync($"/api/v1/plugins/{HelloId}/settings"));
        Assert.Equal("hola", settings["greeting"]!.GetValue<string>());
        Assert.Null(settings["api_token"]);
        Assert.DoesNotContain("s3cret", settings.ToJsonString());
    }

    [Fact]
    public async Task Reinstall_OfAVersionThatNoLongerMarksAFieldSecret_DropsItsStoredValue()
    {
        const string open = """{ "type": "object", "properties": { "greeting": { "type": "string" }, "api_token": { "type": "string" } }, "required": ["greeting"] }""";
        var (admin, _, sourceId, hello, baseUrl, _) = await InstalledAsync(registry => registry.Publish(TestPluginRegistry.Manifest(version: "2.0.0", settingsSchema: open)));
        await PutSettingsAsync(admin, new { greeting = "hola", api_token = "s3cret" }, await ETagOf(admin, $"/api/v1/plugins/{HelloId}/settings"));
        Assert.True((await CallAsync(admin, HttpMethod.Delete, $"/api/v1/plugins/{HelloId}")).IsSuccessStatusCode);

        await InstallAsync(admin, InstallBody(sourceId, baseUrl, version: "2.0.0"), hello);

        var settings = await BodyOfAsync(await admin.GetAsync($"/api/v1/plugins/{HelloId}/settings"));
        Assert.Equal("hola", settings["greeting"]!.GetValue<string>());
        Assert.DoesNotContain("s3cret", settings.ToJsonString());
    }

    [Fact]
    public async Task Reinstall_BumpsThePermissionVersionOfEveryUserHoldingThePluginRole()
    {
        var (admin, _, sourceId, hello, baseUrl, _) = await InstalledAsync();
        var holder = await CreateUserAsync("cajero");
        await ExecuteSqlAsync(
            "INSERT INTO identity.user_roles (id, user_id, role_id, created_at, updated_at, version) SELECT gen_random_uuid(), @user, id, now(), now(), 1 FROM identity.roles WHERE code = @code",
            ("user", holder.Id),
            ("code", "plugin:" + HelloId));
        var before = await ScalarAsync<int>("SELECT perm_version FROM identity.users WHERE id = @id", ("id", holder.Id));
        Assert.True((await CallAsync(admin, HttpMethod.Delete, $"/api/v1/plugins/{HelloId}")).IsSuccessStatusCode);

        await InstallAsync(admin, InstallBody(sourceId, baseUrl), hello);

        Assert.True(await ScalarAsync<int>("SELECT perm_version FROM identity.users WHERE id = @id", ("id", holder.Id)) > before);
    }

    [Fact]
    public async Task HelloPlugin_DoesNotMapTheUnauthenticatedReceivedListUnlessItIsEnabled()
    {
        var (state, baseUrl) = await StartHelloAsync();
        using var http = new HttpClient();
        Assert.Equal(HttpStatusCode.NotFound, (await http.GetAsync(baseUrl + "/pos/received")).StatusCode);

        var exposed = new HelloPluginState { ExposeReceived = true };
        var app = await HelloPluginApp.StartAsync(exposed);
        try
        {
            Assert.Equal(HttpStatusCode.OK, (await http.GetAsync(HelloPluginApp.BaseUrlOf(app) + "/pos/received")).StatusCode);
        }
        finally
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }

        Assert.False(state.ExposeReceived);
    }

    [Fact]
    public async Task Uninstall_WithPurge_DeletesTheSettingsAndTheRow()
    {
        var (admin, _, _, _, _, _) = await InstalledAsync();
        await PutSettingsAsync(admin, new { greeting = "hola" }, await ETagOf(admin, $"/api/v1/plugins/{HelloId}/settings"));

        var removed = await CallAsync(admin, HttpMethod.Delete, $"/api/v1/plugins/{HelloId}?purge=true");

        Assert.True(removed.IsSuccessStatusCode, removed.StatusCode.ToString());
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM integrations.plugins"));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/plugins/{HelloId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/v1/plugins/{HelloId}/settings")).StatusCode);
    }

    [Fact]
    public async Task APluginOwnedSubscription_CannotBeChangedThroughTheWebhooksApi()
    {
        var (admin, _, _, _, _, _) = await InstalledAsync();
        var id = await ScalarAsync<Guid>("SELECT id FROM integrations.webhook_subscriptions WHERE owner_plugin_id IS NOT NULL");
        var url = $"/api/v1/webhooks/{id}";

        Assert.Equal("PLUGIN_OWNED", await ProblemAsync(await CallAsync(admin, HttpMethod.Patch, url, new { description = "x" }, "\"1\""), HttpStatusCode.Conflict));
        Assert.Equal("PLUGIN_OWNED", await ProblemAsync(await admin.DeleteAsync(url), HttpStatusCode.Conflict));
        Assert.Equal("PLUGIN_OWNED", await ProblemAsync(await CallAsync(admin, HttpMethod.Post, url + "/rotate-secret"), HttpStatusCode.Conflict));
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task WhenItsSubscriptionIsSuspended_ThePluginGoesToError_AndEnablingRecoversIt()
    {
        var admin = await CreateAdminClientAsync();
        var (registry, sourceId) = await StartRegistryAsync(admin);
        registry.Publish(TestPluginRegistry.Manifest());
        await InstallAsync(admin, InstallBody(sourceId, Unreachable));
        await ExecuteSqlAsync("UPDATE integrations.webhook_subscriptions SET consecutive_failures = 49");
        var till = await OpenTillAsync();
        await CompleteAsync(till.Client, await SaleOfAsync(till.Client, await PlainProductAsync("Pan", "2000.0000")), CashPayment("2000.0000", "2000.0000"));

        await DrainAsync();

        Assert.Equal("ERROR", await StatusOf(admin));
        Assert.Equal(1, await AuditCountAsync("integrations.plugin.failed"));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'plugin.failed'"));

        var enabled = await BodyOfAsync(await CallAsync(admin, HttpMethod.Post, $"/api/v1/plugins/{HelloId}/enable"));
        Assert.Equal("ACTIVE", enabled["status"]!.GetValue<string>());
        Assert.Equal("ACTIVE", await SubscriptionStatusAsync());
    }

    [Fact]
    public async Task TheRegistry_ListsThePluginsOfEverySource_WithTheInstalledVersionAndCompatibility()
    {
        var (admin, _, _, _, _, _) = await InstalledAsync(registry => registry.Publish(TestPluginRegistry.Manifest(id: "co.example.other", coreCompat: ">=9.0.0")));

        var listing = await BodyOfAsync(await admin.GetAsync("/api/v1/plugins/registry"));

        var hello = listing["data"]!.AsArray().Single(plugin => plugin!["id"]!.GetValue<string>() == HelloId)!;
        Assert.Equal("1.0.0", hello["installed_version"]!.GetValue<string>());
        Assert.True(hello["versions"]![0]!["compatible"]!.GetValue<bool>());
        var other = listing["data"]!.AsArray().Single(plugin => plugin!["id"]!.GetValue<string>() == "co.example.other")!;
        Assert.False(other["versions"]![0]!["compatible"]!.GetValue<bool>());
        Assert.Single((await BodyOfAsync(await admin.GetAsync("/api/v1/plugins/registry?q=co.example")))["data"]!.AsArray());
    }

    [Fact]
    public async Task TheRegistryIndex_IsCachedForFiveMinutes()
    {
        var (admin, registry, _, _, _, _) = await InstalledAsync();
        await admin.GetAsync("/api/v1/plugins/registry");
        var requests = registry.IndexRequests;

        await admin.GetAsync("/api/v1/plugins/registry");
        await admin.GetAsync("/api/v1/plugins/registry?q=x");

        Assert.Equal(requests, registry.IndexRequests);
    }

    [Fact]
    public async Task RegistrySources_CanBeCreatedListedAndDeleted_ButNotWhileAPluginUsesThem()
    {
        var (admin, _, sourceId, _, _, _) = await InstalledAsync();
        var created = await BodyOfAsync(await CallAsync(admin, HttpMethod.Post, "/api/v1/plugins/registry-sources", new { name = "Spare", url = "https://registry.example.com/index.json", trusted_keys = new[] { "garbage" } }), (HttpStatusCode)400);
        Assert.Equal("VALIDATION_FAILED", created["code"]!.GetValue<string>());

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.DeleteAsync($"/api/v1/plugins/registry-sources/{sourceId}")).StatusCode);
        Assert.Single((await BodyOfAsync(await admin.GetAsync("/api/v1/plugins/registry-sources")))["data"]!.AsArray(), source => source!["id"]!.GetValue<Guid>() == sourceId);
    }
}
