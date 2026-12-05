// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Application.Plugins;

/// <summary>An installed plugin as returned by the API.</summary>
/// <param name="Id">The plugin id.</param>
/// <param name="Name">Display name.</param>
/// <param name="InstalledVersion">The installed version.</param>
/// <param name="Status">ACTIVE, DISABLED, ERROR or UNINSTALLED.</param>
/// <param name="Author">Author.</param>
/// <param name="License">License.</param>
/// <param name="Homepage">Home page.</param>
/// <param name="Description">Description.</param>
/// <param name="CoreCompat">The core range the plugin supports.</param>
/// <param name="Permissions">The permissions the plugin holds.</param>
/// <param name="Events">The events it subscribes to.</param>
/// <param name="Hooks">The contracts and operations it implements (<c>blocking</c> per operation).</param>
/// <param name="UiExtensions">The <c>ui_extensions</c> of the manifest, for the frontend.</param>
/// <param name="Manifest">The manifest as downloaded.</param>
/// <param name="SourceId">The registry source.</param>
/// <param name="BaseUrl">The URL of the service.</param>
/// <param name="ServiceUserId">The service account.</param>
/// <param name="ApiKeyId">The API key of the account.</param>
/// <param name="SubscriptionId">The webhook subscription of the plugin.</param>
/// <param name="ConsecutiveHookTimeouts">Blocking hook timeouts in a row.</param>
/// <param name="InstalledAt">The instant of the (last) install.</param>
/// <param name="CreatedAt">Instant the record was created.</param>
/// <param name="UpdatedAt">Instant it was last changed.</param>
/// <param name="Version">Optimistic-concurrency version.</param>
public record PluginDto(
    string Id,
    string Name,
    string InstalledVersion,
    string Status,
    string Author,
    string License,
    string? Homepage,
    string? Description,
    string CoreCompat,
    IReadOnlyList<string> Permissions,
    IReadOnlyList<string> Events,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, HookOperation>> Hooks,
    JsonElement? UiExtensions,
    JsonElement Manifest,
    Guid SourceId,
    string BaseUrl,
    Guid? ServiceUserId,
    Guid? ApiKeyId,
    Guid? SubscriptionId,
    int ConsecutiveHookTimeouts,
    DateTimeOffset InstalledAt,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    int Version) : IVersioned
{
    /// <summary>Builds the DTO of a plugin.</summary>
    /// <param name="plugin">The plugin.</param>
    /// <returns>The DTO.</returns>
    public static PluginDto From(Plugin plugin)
    {
        var parsed = PluginManifestParser.Parse(plugin.Manifest);
        var manifest = parsed.IsSuccess ? parsed.Value : null;
        using var document = JsonDocument.Parse(plugin.Manifest);
        JsonElement? ui = manifest?.UiExtensions is { } text ? JsonDocument.Parse(text).RootElement.Clone() : null;
        return new PluginDto(
            plugin.Id,
            manifest?.Name ?? plugin.Id,
            plugin.PluginVersion,
            plugin.Status.ToString().ToUpperInvariant(),
            manifest?.Author ?? string.Empty,
            manifest?.License ?? string.Empty,
            manifest?.Homepage,
            manifest?.Description,
            manifest?.CoreCompat ?? string.Empty,
            manifest?.Permissions ?? [],
            manifest?.Events ?? [],
            manifest?.Hooks ?? new Dictionary<string, IReadOnlyDictionary<string, HookOperation>>(),
            ui,
            document.RootElement.Clone(),
            plugin.SourceId,
            plugin.BaseUrl,
            plugin.ServiceUserId,
            plugin.ApiKeyId,
            plugin.SubscriptionId,
            plugin.ConsecutiveHookTimeouts,
            plugin.InstalledAt,
            plugin.CreatedAt,
            plugin.UpdatedAt,
            plugin.Version);
    }
}

/// <summary>A plugin just installed: the plugin plus the credentials to configure its container, which cannot be read again.</summary>
public sealed record InstalledPluginDto : PluginDto
{
    /// <summary>Initializes a new instance of the <see cref="InstalledPluginDto"/> class.</summary>
    /// <param name="source">The plugin.</param>
    /// <param name="apiKey">The API key of its service account (<c>pos_sk_...</c>).</param>
    /// <param name="signingSecret">The secret that signs what the core sends to the plugin (<c>whsec_...</c>).</param>
    public InstalledPluginDto(PluginDto source, string apiKey, string signingSecret)
        : base(source)
    {
        ApiKey = apiKey;
        SigningSecret = signingSecret;
    }

    /// <summary>Gets the API key of the service account (<c>pos_sk_...</c>).</summary>
    public string ApiKey { get; init; }

    /// <summary>Gets the secret that signs what the core sends to the plugin (<c>whsec_...</c>).</summary>
    public string SigningSecret { get; init; }
}

/// <summary>The settings of a plugin as returned by the API: secret fields are <c>null</c> with <c>&lt;field&gt;_set</c>.</summary>
/// <param name="Body">The masked settings.</param>
/// <param name="Version">Version of the plugin record, the <c>If-Match</c> of the PUT.</param>
public sealed record PluginSettingsResponse(JsonObject Body, int Version) : IVersioned;

/// <summary>The outcome of a ping.</summary>
/// <param name="PluginId">The plugin.</param>
/// <param name="Status">OK, TIMEOUT, FAILED or NO_PROVIDER.</param>
/// <param name="LatencyMs">Milliseconds the call took.</param>
/// <param name="StatusCode">HTTP status of the answer, if any.</param>
/// <param name="Response">The answer of the plugin, if it sent JSON.</param>
/// <param name="Error">What went wrong.</param>
public sealed record PluginPingDto(string PluginId, string Status, int LatencyMs, int? StatusCode, JsonElement? Response, string? Error);

/// <summary>A registry source as returned by the API (the keys are public).</summary>
/// <param name="Id">Identifier.</param>
/// <param name="Name">Display name.</param>
/// <param name="Url">URL of the index.</param>
/// <param name="TrustedKeys">The public keys that sign the plugins of the source (PEM).</param>
/// <param name="Enabled">Whether it is used.</param>
/// <param name="CreatedAt">Instant it was created.</param>
/// <param name="UpdatedAt">Instant it was last changed.</param>
/// <param name="Version">Optimistic-concurrency version.</param>
public sealed record PluginRegistrySourceDto(Guid Id, string Name, string Url, IReadOnlyList<string> TrustedKeys, bool Enabled, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, int Version) : IVersioned
{
    /// <summary>Builds the DTO of a source.</summary>
    /// <param name="source">The source.</param>
    /// <returns>The DTO.</returns>
    public static PluginRegistrySourceDto From(PluginRegistrySource source) =>
        new(source.Id, source.Name, source.Url, source.TrustedKeys, source.Enabled, source.CreatedAt, source.UpdatedAt, source.Version);
}

/// <summary>A version of a plugin a registry offers.</summary>
/// <param name="Version">The SemVer version.</param>
/// <param name="CoreCompat">The core range.</param>
/// <param name="Compatible">Whether the running core is inside the range.</param>
public sealed record RegistryVersionDto(string Version, string CoreCompat, bool Compatible);

/// <summary>A plugin offered by a registry source.</summary>
/// <param name="SourceId">The source.</param>
/// <param name="SourceName">Its name.</param>
/// <param name="Id">The plugin id.</param>
/// <param name="Name">Display name.</param>
/// <param name="Description">Description.</param>
/// <param name="InstalledVersion">The installed version, or null when the plugin is not installed.</param>
/// <param name="Versions">The versions available.</param>
public sealed record RegistryPluginDto(Guid SourceId, string SourceName, string Id, string Name, string? Description, string? InstalledVersion, IReadOnlyList<RegistryVersionDto> Versions);

/// <summary>The plugins the active sources offer, and the sources that could not be read.</summary>
/// <param name="Data">The plugins.</param>
/// <param name="UnavailableSources">The names of the sources that did not answer.</param>
public sealed record RegistryListDto(IReadOnlyList<RegistryPluginDto> Data, IReadOnlyList<string> UnavailableSources);
