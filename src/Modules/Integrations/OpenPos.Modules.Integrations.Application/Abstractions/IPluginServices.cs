// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Application.Abstractions;

/// <summary>A version a registry offers.</summary>
/// <param name="Version">The SemVer version.</param>
/// <param name="CoreCompat">The core range, as the index says.</param>
/// <param name="ManifestUrl">Where the manifest is downloaded from.</param>
/// <param name="Signature">Base64 ECDSA signature of the manifest bytes.</param>
public sealed record RegistryVersion(string Version, string CoreCompat, string ManifestUrl, string Signature);

/// <summary>A plugin a registry offers.</summary>
/// <param name="Id">The plugin id.</param>
/// <param name="Name">Display name.</param>
/// <param name="Description">Description, if any.</param>
/// <param name="Versions">The versions.</param>
public sealed record RegistryPlugin(string Id, string Name, string? Description, IReadOnlyList<RegistryVersion> Versions);

/// <summary>Reads registries and manifests through the outbound client (SSRF checked, no redirects).</summary>
public interface IPluginRegistryClient
{
    /// <summary>Gets the plugins of a source; the index is cached for 5 minutes.</summary>
    /// <param name="source">The source.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The plugins, or PROVIDER_UNAVAILABLE when the index cannot be read.</returns>
    Task<Result<IReadOnlyList<RegistryPlugin>>> GetIndexAsync(PluginRegistrySource source, CancellationToken cancellationToken);

    /// <summary>Downloads a manifest: the exact bytes, which are what the signature covers.</summary>
    /// <param name="url">The manifest URL.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The bytes, or PROVIDER_UNAVAILABLE.</returns>
    Task<Result<byte[]>> DownloadManifestAsync(string url, CancellationToken cancellationToken);
}

/// <summary>Validates the settings of a plugin against its JSON Schema (draft 2020-12).</summary>
public interface IPluginSettingsValidator
{
    /// <summary>Validates settings.</summary>
    /// <param name="schemaJson">The <c>settings_schema</c> of the manifest.</param>
    /// <param name="settings">The settings.</param>
    /// <returns>The problems, one per path; empty when the settings are valid.</returns>
    IReadOnlyList<FieldError> Validate(string schemaJson, JsonNode settings);
}

/// <summary>A lifecycle notification waiting for the commit of the operation that caused it.</summary>
/// <param name="PluginId">The plugin.</param>
/// <param name="BaseUrl">Its base URL.</param>
/// <param name="SecretEncrypted">Its signing secret, encrypted.</param>
/// <param name="Event">One of <c>installed enabled disabled upgraded uninstalled settings_changed</c>.</param>
/// <param name="Purge">For <c>uninstalled</c>: whether the plugin was purged.</param>
public sealed record PluginNotice(string PluginId, string BaseUrl, string SecretEncrypted, string Event, bool? Purge = null);

/// <summary>
/// Sends <c>POST {base_url}/pos/lifecycle</c> to the plugin (API-03 RN-9), signed and non-blocking. The handlers queue the notices while they run
/// inside the transaction; the endpoint flushes them after the commit, and a failure is only logged.
/// </summary>
public interface IPluginLifecycleNotifier
{
    /// <summary>Queues a notice.</summary>
    /// <param name="notice">The notice.</param>
    void Enqueue(PluginNotice notice);

    /// <summary>Sends the queued notices (3 s each) and forgets them; never throws for a plugin that does not answer.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when every notice was tried.</returns>
    Task FlushAsync(CancellationToken cancellationToken);
}
