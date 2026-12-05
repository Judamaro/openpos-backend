// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Infrastructure;

/// <summary>
/// A plugin registry on a random loopback port for the plugin tests: it serves an index and the manifests, signs them with a throw-away ECDSA P-256 key
/// (TEST ONLY, generated per run) and can serve a manifest that differs from the one that was signed.
/// </summary>
public sealed class TestPluginRegistry : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly List<JsonObject> _plugins = [];
    private readonly Dictionary<string, byte[]> _files = [];
    private int _indexRequests;

    private TestPluginRegistry(WebApplication app, string baseUrl)
    {
        _app = app;
        BaseUrl = baseUrl;
    }

    /// <summary>Gets how many times the index was requested.</summary>
    public int IndexRequests => Volatile.Read(ref _indexRequests);

    /// <summary>Gets the base URL of the registry server.</summary>
    public string BaseUrl { get; }

    /// <summary>Gets the URL of the index.</summary>
    public string IndexUrl => BaseUrl + "/index.json";

    /// <summary>Gets the public key (PEM) that verifies what <see cref="Publish"/> signs.</summary>
    public string PublicKeyPem => _key.ExportSubjectPublicKeyInfoPem();

    /// <summary>Starts a registry.</summary>
    /// <returns>The running registry.</returns>
    public static async Task<TestPluginRegistry> StartAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        var app = builder.Build();
        TestPluginRegistry? registry = null;
        app.Run(async context =>
        {
            byte[]? content;
            if (context.Request.Path.Value == "/index.json")
            {
                Interlocked.Increment(ref registry!._indexRequests);
            }

            lock (registry!._files)
            {
                registry._files.TryGetValue(context.Request.Path.Value ?? string.Empty, out content);
            }

            if (content is null)
            {
                context.Response.StatusCode = 404;
                return;
            }

            context.Response.ContentType = "application/json";
            await context.Response.Body.WriteAsync(content);
        });
        await app.StartAsync();
        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First().TrimEnd('/');
        registry = new TestPluginRegistry(app, address);
        registry.Rebuild();
        return registry;
    }

    /// <summary>Publishes a version: the manifest is signed with the registry key and added to the index.</summary>
    /// <param name="manifest">The manifest JSON (it is signed and served byte for byte).</param>
    /// <param name="servedInstead">When set, the registry serves these bytes while the signature is that of <paramref name="manifest"/> (a manifest changed after signing).</param>
    /// <param name="signingKey">A different key to sign with (an untrusted publisher), or null for the registry key.</param>
    public void Publish(string manifest, string? servedInstead = null, ECDsa? signingKey = null)
    {
        var node = JsonNode.Parse(manifest)!;
        var signature = Convert.ToBase64String((signingKey ?? _key).SignData(Encoding.UTF8.GetBytes(manifest), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));
        AddEntry(node["id"]!.GetValue<string>(), node["name"]!.GetValue<string>(), node["version"]!.GetValue<string>(), node["core_compat"]!.GetValue<string>(), servedInstead ?? manifest, signature);
    }

    /// <summary>Lists a manifest with a signature that was made elsewhere (the sample plugin ships its own).</summary>
    /// <param name="manifest">The manifest JSON, served as it is.</param>
    /// <param name="signature">The base64 signature.</param>
    public void AddSigned(string manifest, string signature)
    {
        var node = JsonNode.Parse(manifest)!;
        AddEntry(node["id"]!.GetValue<string>(), node["name"]!.GetValue<string>(), node["version"]!.GetValue<string>(), node["core_compat"]!.GetValue<string>(), manifest, signature);
    }

    /// <summary>Replaces what the index entry of a plugin version points at by another manifest, signed with the registry key.</summary>
    /// <param name="id">The plugin id of the index entry.</param>
    /// <param name="version">The version of the index entry.</param>
    /// <param name="manifest">The manifest that is served (and signed) for it.</param>
    public void PublishAs(string id, string version, string manifest)
    {
        var signature = Convert.ToBase64String(_key.SignData(Encoding.UTF8.GetBytes(manifest), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));
        lock (_files)
        {
            _files[$"/manifests/{id}/{version}.json"] = Encoding.UTF8.GetBytes(manifest);
        }

        var entry = _plugins.Single(plugin => plugin["id"]!.GetValue<string>() == id);
        ((JsonArray)entry["versions"]!).Single(candidate => candidate!["version"]!.GetValue<string>() == version)!["signature"] = signature;
        Rebuild();
    }

    private void AddEntry(string id, string name, string version, string coreCompat, string served, string signature)
    {
        var path = $"/manifests/{id}/{version}.json";
        lock (_files)
        {
            _files[path] = Encoding.UTF8.GetBytes(served);
        }

        var entry = _plugins.FirstOrDefault(plugin => plugin["id"]!.GetValue<string>() == id);
        if (entry is null)
        {
            entry = new JsonObject { ["id"] = id, ["name"] = name, ["description"] = "test plugin", ["versions"] = new JsonArray() };
            _plugins.Add(entry);
        }

        ((JsonArray)entry["versions"]!).Add(new JsonObject
        {
            ["version"] = version,
            ["core_compat"] = coreCompat,
            ["manifest_url"] = BaseUrl + path,
            ["signature"] = signature,
        });
        Rebuild();
    }

    /// <summary>Builds the manifest of a test plugin.</summary>
    /// <param name="id">The plugin id.</param>
    /// <param name="version">The version.</param>
    /// <param name="permissions">The permissions it requests.</param>
    /// <param name="events">The events it subscribes to.</param>
    /// <param name="coreCompat">The core range.</param>
    /// <param name="hooks">The <c>hooks</c> object as JSON, or null for <c>Diagnostics.ping</c> non-blocking.</param>
    /// <param name="settingsSchema">The settings schema as JSON, or null for the default one (a required greeting and a secret token).</param>
    /// <returns>The manifest JSON.</returns>
    public static string Manifest(string id = "co.openpos.hello", string version = "1.0.0", string[]? permissions = null, string[]? events = null, string coreCompat = ">=0.0.0 <1.0.0", string? hooks = null, string? settingsSchema = null) =>
        new JsonObject
        {
            ["id"] = id,
            ["name"] = "Hello plugin",
            ["version"] = version,
            ["author"] = "Tests",
            ["license"] = "MIT",
            ["core_compat"] = coreCompat,
            ["permissions"] = new JsonArray([.. (permissions ?? ["reports.sales.read"]).Select(permission => (JsonNode?)permission)]),
            ["events"] = new JsonArray([.. (events ?? ["sale.completed"]).Select(type => (JsonNode?)type)]),
            ["hooks"] = JsonNode.Parse(hooks ?? """{ "Diagnostics": { "ping": { "blocking": false } } }"""),
            ["settings_schema"] = JsonNode.Parse(settingsSchema ?? DefaultSettingsSchema),
            ["ui_extensions"] = new JsonArray(new JsonObject { ["slot"] = "settings" }),
        }.ToJsonString(new JsonSerializerOptions { WriteIndented = true });

    /// <summary>The settings schema of <see cref="Manifest"/> when none is given.</summary>
    public const string DefaultSettingsSchema = """
        { "type": "object",
          "properties": { "greeting": { "type": "string", "maxLength": 20 }, "retries": { "type": "integer", "minimum": 0 }, "api_token": { "type": "string", "x-secret": true } },
          "required": ["greeting"], "additionalProperties": false }
        """;

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
        _key.Dispose();
    }

    private void Rebuild()
    {
        var index = new JsonObject { ["plugins"] = new JsonArray([.. _plugins.Select(plugin => (JsonNode?)plugin.DeepClone())]) };
        lock (_files)
        {
            _files["/index.json"] = Encoding.UTF8.GetBytes(index.ToJsonString());
        }
    }
}
