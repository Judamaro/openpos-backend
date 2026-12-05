// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>API-03: installing a plugin from a signed registry: signature, compatibility, permissions, the service account, the subscription and the credentials.</summary>
[Collection(ApiCollection.Name)]
public sealed class PluginInstallTests(OpenPosFixture fixture) : PluginTestBase(fixture)
{
    /// <summary>A base URL where nothing listens: connection refused at once, so lifecycle notices cost nothing.</summary>
    private const string Unreachable = "http://127.0.0.1:9/plugin";

    [Fact]
    public async Task Install_WithTheApprovedPermissions_CreatesTheAccountTheKeyAndTheSubscription_AndTheSignedEventArrives()
    {
        var admin = await CreateAdminClientAsync();
        var (registry, sourceId) = await StartRegistryAsync(admin);
        var (hello, baseUrl) = await StartHelloAsync();
        registry.Publish(TestPluginRegistry.Manifest());

        var response = await TryInstallAsync(admin, InstallBody(sourceId, baseUrl));
        var installed = await BodyOfAsync(response, HttpStatusCode.Created);
        hello.SigningSecret = installed["signing_secret"]!.GetValue<string>();

        Assert.Equal("ACTIVE", installed["status"]!.GetValue<string>());
        Assert.Equal(HelloId, installed["id"]!.GetValue<string>());
        Assert.Equal("1.0.0", installed["installed_version"]!.GetValue<string>());
        Assert.StartsWith("whsec_", installed["signing_secret"]!.GetValue<string>());
        Assert.StartsWith("pos_sk_", installed["api_key"]!.GetValue<string>());
        Assert.Equal($"/api/v1/plugins/{HelloId}", response.Headers.Location!.OriginalString);
        Assert.NotNull(response.Headers.ETag);
        Assert.Equal("settings", installed["ui_extensions"]![0]!["slot"]!.GetValue<string>());
        Assert.False((await BodyOfAsync(await admin.GetAsync($"/api/v1/plugins/{HelloId}")) as JsonObject)!.ContainsKey("api_key"));

        // The role holds exactly the approved permissions, is a system role and the roles API cannot change it.
        Assert.Equal(["reports.sales.read"], await RolePermissionsAsync());
        var roles = await BodyOfAsync(await admin.GetAsync("/api/v1/roles"));
        var role = roles["data"]!.AsArray().Single(candidate => candidate!["code"]!.GetValue<string>() == "plugin:" + HelloId)!;
        Assert.True(role["is_system"]!.GetValue<bool>());
        Assert.Equal("SYSTEM_ROLE_IMMUTABLE", await ProblemAsync(await CallAsync(admin, HttpMethod.Patch, $"/api/v1/roles/{role["id"]!.GetValue<Guid>()}", new { name = "Hacked" }, "\"1\""), HttpStatusCode.Conflict));
        Assert.Equal("SYSTEM_ROLE_IMMUTABLE", await ProblemAsync(await admin.DeleteAsync($"/api/v1/roles/{role["id"]!.GetValue<Guid>()}"), HttpStatusCode.Conflict));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM identity.users WHERE username = @name AND is_service_account", ("name", "plugin:" + HelloId)));

        // A call with its API key may read what it was approved for and gets 403 on anything else.
        var plugin = ApiKeyClient(installed["api_key"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.Forbidden, (await plugin.PatchAsJsonAsync($"/api/v1/products/{Guid.CreateVersion7()}", new { name = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await plugin.GetAsync("/api/v1/plugins")).StatusCode);

        // Its own subscription: owned, pointing at base_url + /pos/events, signed with the same secret.
        var webhooks = await BodyOfAsync(await admin.GetAsync("/api/v1/webhooks"));
        var owned = webhooks["data"]!.AsArray().Single()!;
        Assert.Equal(HelloId, owned["owner_plugin_id"]!.GetValue<string>());
        Assert.Equal(baseUrl + "/pos/events", owned["url"]!.GetValue<string>());
        Assert.Equal(["sale.completed"], owned["event_types"]!.AsArray().Select(type => type!.GetValue<string>()));
        Assert.Equal(await ScalarAsync<string>("SELECT secret_encrypted FROM integrations.plugins"), await ScalarAsync<string>("SELECT secret_encrypted FROM integrations.webhook_subscriptions"));

        var till = await OpenTillAsync();
        var sale = await SaleOfAsync(till.Client, await PlainProductAsync("Gaseosa", "11900.0000"));
        var done = await CompleteAsync(till.Client, sale, CashPayment("11900.0000", "11900.0000"));
        await DrainAsync();

        var received = Assert.Single(hello.Received, request => request.Kind == "event");
        Assert.Equal("sale.completed", received.Type);
        Assert.Equal(IdOf(done), JsonNode.Parse(received.Body)!["payload"]!["sale_id"]!.GetValue<Guid>());

        Assert.Equal(1, await AuditCountAsync("integrations.plugin.installed"));
        var audit = await ScalarAsync<string>("SELECT after::text FROM platform.audit_log WHERE action = 'integrations.plugin.installed'");
        Assert.Contains("reports.sales.read", audit);
        Assert.DoesNotContain("whsec_", audit);
        Assert.DoesNotContain("pos_sk_", audit);
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'plugin.installed'"));
    }

    [Fact]
    public async Task Install_AModifiedManifest_Returns422PluginSignatureInvalid_AndInstallsNothing()
    {
        var admin = await CreateAdminClientAsync();
        var (registry, sourceId) = await StartRegistryAsync(admin);
        var manifest = TestPluginRegistry.Manifest();
        registry.Publish(manifest, servedInstead: manifest.Replace("reports.sales.read", "catalog.products.update", StringComparison.Ordinal));

        var response = await TryInstallAsync(admin, InstallBody(sourceId, Unreachable, permissions: "catalog.products.update"));

        Assert.Equal("PLUGIN_SIGNATURE_INVALID", await ProblemAsync(response, HttpStatusCode.UnprocessableEntity));
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM integrations.plugins"));
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM identity.users WHERE is_service_account"));
    }

    [Fact]
    public async Task Install_ASignatureFromAnUntrustedKey_Returns422PluginSignatureInvalid()
    {
        var admin = await CreateAdminClientAsync();
        var (registry, sourceId) = await StartRegistryAsync(admin);
        using var stranger = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        registry.Publish(TestPluginRegistry.Manifest(), signingKey: stranger);

        var response = await TryInstallAsync(admin, InstallBody(sourceId, Unreachable));

        Assert.Equal("PLUGIN_SIGNATURE_INVALID", await ProblemAsync(response, HttpStatusCode.UnprocessableEntity));
    }

    [Fact]
    public async Task Install_WhenCoreCompatExcludesTheRunningCore_Returns409PluginIncompatible()
    {
        var admin = await CreateAdminClientAsync();
        var (registry, sourceId) = await StartRegistryAsync(admin);
        registry.Publish(TestPluginRegistry.Manifest(coreCompat: ">=9.0.0"));

        var response = await TryInstallAsync(admin, InstallBody(sourceId, Unreachable));

        Assert.Equal("PLUGIN_INCOMPATIBLE", await ProblemAsync(response, HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Install_APluginThatIsAlreadyInstalled_Returns409()
    {
        var admin = await CreateAdminClientAsync();
        var (registry, sourceId) = await StartRegistryAsync(admin);
        var (_, baseUrl) = await StartHelloAsync();
        registry.Publish(TestPluginRegistry.Manifest());
        await InstallAsync(admin, InstallBody(sourceId, baseUrl));

        var again = await TryInstallAsync(admin, InstallBody(sourceId, baseUrl));

        Assert.Equal("PLUGIN_ALREADY_INSTALLED", await ProblemAsync(again, HttpStatusCode.Conflict));
    }

    [Theory]
    [InlineData("roles.manage")]
    [InlineData("plugins.manage")]
    [InlineData("integrations.webhooks.manage")]
    [InlineData("users.create")]
    [InlineData("system.keys.manage")]
    [InlineData("sales.read")]
    public async Task Install_AskingForAPermissionThatEscalatesOrDoesNotExist_Returns403PluginPermissionDenied(string permission)
    {
        var admin = await CreateAdminClientAsync();
        var (registry, sourceId) = await StartRegistryAsync(admin);
        registry.Publish(TestPluginRegistry.Manifest(permissions: ["reports.sales.read", permission]));

        var response = await TryInstallAsync(admin, InstallBody(sourceId, Unreachable, permissions: ["reports.sales.read", permission]));

        var body = await BodyOfAsync(response, HttpStatusCode.Forbidden);
        Assert.Equal("PLUGIN_PERMISSION_DENIED", body["code"]!.GetValue<string>());
        Assert.Equal(permission, body["errors"]![0]!["message"]!.GetValue<string>());
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM integrations.plugins"));
    }

    [Fact]
    public async Task Install_ApprovingMoreOrLessThanTheManifestAsks_Returns400WithTheDifference()
    {
        var admin = await CreateAdminClientAsync();
        var (registry, sourceId) = await StartRegistryAsync(admin);
        registry.Publish(TestPluginRegistry.Manifest(permissions: ["reports.sales.read", "catalog.read"]));

        var response = await TryInstallAsync(admin, InstallBody(sourceId, Unreachable, permissions: ["reports.sales.read", "customers.read"]));

        var body = await BodyOfAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal("VALIDATION_FAILED", body["code"]!.GetValue<string>());
        var codes = body["errors"]!.AsArray().Select(error => error!["code"]!.GetValue<string>()).ToList();
        Assert.Contains("missing_permission", codes);
        Assert.Contains("unrequested_permission", codes);
    }

    [Fact]
    public async Task Install_TheManifestOfAnotherPluginOrVersion_IsRejected()
    {
        var admin = await CreateAdminClientAsync();
        var (registry, sourceId) = await StartRegistryAsync(admin);
        registry.Publish(TestPluginRegistry.Manifest());
        registry.Publish(TestPluginRegistry.Manifest(version: "2.0.0"), servedInstead: TestPluginRegistry.Manifest(version: "2.0.1"));

        // The index entry of 2.0.0 points at a manifest that says 2.0.1: the bytes are not what was signed, so the signature fails first.
        Assert.Equal("PLUGIN_SIGNATURE_INVALID", await ProblemAsync(await TryInstallAsync(admin, InstallBody(sourceId, Unreachable, version: "2.0.0")), HttpStatusCode.UnprocessableEntity));
        Assert.Equal(HttpStatusCode.NotFound, (await TryInstallAsync(admin, InstallBody(sourceId, Unreachable, version: "9.9.9"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await TryInstallAsync(admin, InstallBody(sourceId, Unreachable, id: "co.unknown.plugin"))).StatusCode);
    }

    [Fact]
    public async Task Install_ASignedManifestThatIsAnotherPlugin_IsRejectedAsAMismatch()
    {
        var admin = await CreateAdminClientAsync();
        var (registry, sourceId) = await StartRegistryAsync(admin);
        var other = TestPluginRegistry.Manifest(id: "co.other.plugin");
        registry.Publish(TestPluginRegistry.Manifest());
        // Swap what the index entry of co.openpos.hello points at for a manifest of another plugin, signed with the registry key as well.
        registry.PublishAs(HelloId, "1.0.0", other);

        var response = await TryInstallAsync(admin, InstallBody(sourceId, Unreachable));

        var body = await BodyOfAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal("VALIDATION_FAILED", body["code"]!.GetValue<string>());
        Assert.Equal("mismatch", body["errors"]![0]!["code"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("ftp://plugin.example.com")]
    [InlineData("https://user:pass@plugin.example.com")]
    [InlineData("not a url")]
    public async Task Install_AnUnacceptableBaseUrl_Returns422WebhookUrlInvalid(string baseUrl)
    {
        var admin = await CreateAdminClientAsync();
        var (registry, sourceId) = await StartRegistryAsync(admin);
        registry.Publish(TestPluginRegistry.Manifest());

        var body = await BodyOfAsync(await TryInstallAsync(admin, InstallBody(sourceId, baseUrl)), (HttpStatusCode)422);

        Assert.Equal("WEBHOOK_URL_INVALID", body["code"]!.GetValue<string>());
        Assert.Equal("base_url", body["errors"]![0]!["field"]!.GetValue<string>());
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM integrations.plugins"));
    }

    [Fact]
    public async Task Install_AManifestWithAnUnknownEvent_Returns422UnknownEventType()
    {
        var admin = await CreateAdminClientAsync();
        var (registry, sourceId) = await StartRegistryAsync(admin);
        registry.Publish(TestPluginRegistry.Manifest(events: ["sale.completed", "nothing.happened"]));

        var response = await TryInstallAsync(admin, InstallBody(sourceId, Unreachable));

        Assert.Equal("UNKNOWN_EVENT_TYPE", await ProblemAsync(response, HttpStatusCode.UnprocessableEntity));
    }

    [Fact]
    public async Task Install_AMissingField_Returns400()
    {
        var admin = await CreateAdminClientAsync();

        var body = await BodyOfAsync(await TryInstallAsync(admin, new { version = "1.0.0" }), HttpStatusCode.BadRequest);

        var fields = body["errors"]!.AsArray().Select(error => error!["field"]!.GetValue<string>()).ToList();
        Assert.Contains("id", fields);
        Assert.Contains("source_id", fields);
        Assert.Contains("base_url", fields);
    }

    [Fact]
    public async Task Install_WithoutEvents_CreatesNoSubscription()
    {
        var admin = await CreateAdminClientAsync();
        var (registry, sourceId) = await StartRegistryAsync(admin);
        registry.Publish(TestPluginRegistry.Manifest(events: []));

        await InstallAsync(admin, InstallBody(sourceId, Unreachable));

        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM integrations.webhook_subscriptions"));
        Assert.Null((await GetPluginAsync(admin))["subscription_id"]);
    }

    [Fact]
    public async Task Plugins_RequirePluginsManage()
    {
        await CompleteSetupAsync();
        var client = CreateAuthenticatedClient("integrations.webhooks.manage");

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/plugins")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/plugins/registry")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await CallAsync(client, HttpMethod.Post, "/api/v1/plugins", new { })).StatusCode);
    }

    [Fact]
    public async Task TheSamplePlugin_InstallsFromAnIndexThatServesItsOwnManifest()
    {
        var admin = await CreateAdminClientAsync();
        var (registry, sourceId) = await StartRegistryAsync(admin);
        var folder = SampleFolder();
        using var key = ECDsa.Create();
        key.ImportFromPem(await File.ReadAllTextAsync(Path.Combine(folder, "test-keys", "hello-plugin-test.key.pem")));
        registry.AddSigned(await File.ReadAllTextAsync(Path.Combine(folder, "plugin.json")), (await File.ReadAllTextAsync(Path.Combine(folder, "plugin.json.sig"))).Trim());
        // The source of the sample trusts its test key, not the key of the test registry.
        var sample = await BodyOfAsync(await CallAsync(admin, HttpMethod.Post, "/api/v1/plugins/registry-sources", new { name = "Sample", url = registry.IndexUrl, trusted_keys = new[] { await File.ReadAllTextAsync(Path.Combine(folder, "test-keys", "hello-plugin-test.pub.pem")) } }), HttpStatusCode.Created);

        var installed = await InstallAsync(admin, InstallBody(sample["id"]!.GetValue<Guid>(), Unreachable));

        Assert.Equal("co.openpos.hello", installed["id"]!.GetValue<string>());
        Assert.NotEqual(sourceId, sample["id"]!.GetValue<Guid>());
    }

    private static string SampleFolder()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "samples", "hello-plugin");
            if (File.Exists(Path.Combine(candidate, "plugin.json")))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("samples/hello-plugin was not found");
    }
}
