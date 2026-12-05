// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>Helpers of the plugin tests: a signing registry, the sample plugin hosted on Kestrel, and the plugin API.</summary>
public abstract class PluginTestBase(OpenPosFixture fixture) : WebhookTestBase(fixture), IAsyncDisposable
{
    protected const string HelloId = "co.openpos.hello";

    private readonly List<IAsyncDisposable> _disposables = [];

    async ValueTask IAsyncDisposable.DisposeAsync()
    {
        foreach (var disposable in _disposables)
        {
            await disposable.DisposeAsync();
        }

        await DisposeAsync();
    }

    /// <summary>A registry with its source added to the installation.</summary>
    protected async Task<(TestPluginRegistry Registry, Guid SourceId)> StartRegistryAsync(HttpClient admin)
    {
        var registry = await TestPluginRegistry.StartAsync();
        _disposables.Add(registry);
        var response = await CallAsync(admin, HttpMethod.Post, "/api/v1/plugins/registry-sources", new { name = "Test registry", url = registry.IndexUrl, trusted_keys = new[] { registry.PublicKeyPem } });
        var created = await BodyOfAsync(response, HttpStatusCode.Created);
        return (registry, created["id"]!.GetValue<Guid>());
    }

    /// <summary>The sample plugin running on a random port; it accepts timestamps far from now because some tests move the clock.</summary>
    protected async Task<(HelloPluginState State, string BaseUrl)> StartHelloAsync()
    {
        var state = new HelloPluginState { TimestampTolerance = TimeSpan.FromDays(1) };
        var app = await HelloPluginApp.StartAsync(state);
        _disposables.Add(new AppDisposer(app));
        return (state, HelloPluginApp.BaseUrlOf(app));
    }

    protected static object InstallBody(Guid sourceId, string baseUrl, string id = HelloId, string version = "1.0.0", params string[] permissions) =>
        new { id, version, source_id = sourceId, base_url = baseUrl, approved_permissions = permissions.Length == 0 ? new[] { "reports.sales.read" } : permissions };

    protected Task<HttpResponseMessage> TryInstallAsync(HttpClient admin, object body) => CallAsync(admin, HttpMethod.Post, "/api/v1/plugins", body);

    /// <summary>Installs the plugin and tells the running sample the signing secret it was given.</summary>
    protected async Task<JsonNode> InstallAsync(HttpClient admin, object body, HelloPluginState? hello = null)
    {
        var installed = await BodyOfAsync(await TryInstallAsync(admin, body), HttpStatusCode.Created);
        if (hello is not null)
        {
            hello.SigningSecret = installed["signing_secret"]!.GetValue<string>();
        }

        return installed;
    }

    protected HttpClient ApiKeyClient(string key)
    {
        var client = NewClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", key);
        return client;
    }

    protected static async Task<JsonNode> GetPluginAsync(HttpClient admin, string id = HelloId) => await BodyOfAsync(await admin.GetAsync($"/api/v1/plugins/{id}"));

    protected static async Task<string> StatusOf(HttpClient admin, string id = HelloId) =>
        (await BodyOfAsync(await admin.GetAsync($"/api/v1/plugins/{id}")))["status"]!.GetValue<string>();

    protected Task<string?> SubscriptionStatusAsync(string pluginId = HelloId) =>
        ScalarAsync<string>("SELECT status FROM integrations.webhook_subscriptions WHERE owner_plugin_id = @id AND deleted_at IS NULL", ("id", pluginId));

    /// <summary>The permissions the role of a plugin holds.</summary>
    protected async Task<string[]> RolePermissionsAsync(string pluginId = HelloId)
    {
        return await ScalarAsync<string[]>("SELECT array_agg(permission_code ORDER BY permission_code) FROM identity.role_permissions rp JOIN identity.roles r ON r.id = rp.role_id WHERE r.code = @code", ("code", "plugin:" + pluginId)) ?? [];
    }

    protected static async Task<JsonNode> PutSettingsAsync(HttpClient admin, object settings, string version, HttpStatusCode expected = HttpStatusCode.OK, string id = HelloId) =>
        await BodyOfAsync(await CallAsync(admin, HttpMethod.Put, $"/api/v1/plugins/{id}/settings", settings, version), expected);

    /// <summary>The <c>If-Match</c> value that matches the current version of a plugin.</summary>
    protected static async Task<string> ETagOf(HttpClient admin, string path)
    {
        var response = await admin.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return response.Headers.ETag!.Tag;
    }

    private sealed class AppDisposer(WebApplication app) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }
}
