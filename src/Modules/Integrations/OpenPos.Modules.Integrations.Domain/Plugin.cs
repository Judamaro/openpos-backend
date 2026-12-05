// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Domain;

/// <summary>An installed out-of-process plugin (API-03): its signed manifest, its service account, its signing secret and its own webhook subscription.</summary>
public sealed class Plugin : AggregateRoot<string>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private Plugin()
    {
    }

    /// <summary>Gets the installed version.</summary>
    public string PluginVersion { get; private set; } = string.Empty;

    /// <summary>Gets the status.</summary>
    public PluginStatus Status { get; private set; }

    /// <summary>Gets the manifest as downloaded (JSON text).</summary>
    public string Manifest { get; private set; } = "{}";

    /// <summary>Gets the signature of the manifest (base64).</summary>
    public string ManifestSignature { get; private set; } = string.Empty;

    /// <summary>Gets the registry source it was installed from.</summary>
    public Guid SourceId { get; private set; }

    /// <summary>Gets the URL of the service the administrator deployed.</summary>
    public string BaseUrl { get; private set; } = string.Empty;

    /// <summary>Gets the settings, encrypted JSON, or null while none were saved.</summary>
    public string? SettingsEncrypted { get; private set; }

    /// <summary>Gets the signing secret, encrypted (the same one as the plugin subscription).</summary>
    public string SecretEncrypted { get; private set; } = string.Empty;

    /// <summary>Gets the service account of the plugin; it stays after an uninstall so that a reinstall reuses it.</summary>
    public Guid? ServiceUserId { get; private set; }

    /// <summary>Gets the API key of the service account, or null when uninstalled.</summary>
    public Guid? ApiKeyId { get; private set; }

    /// <summary>Gets the webhook subscription of the plugin, or null when it has no events or is uninstalled.</summary>
    public Guid? SubscriptionId { get; private set; }

    /// <summary>Gets the blocking hook timeouts in a row.</summary>
    public int ConsecutiveHookTimeouts { get; private set; }

    /// <summary>Gets the instant of the (last) install.</summary>
    public DateTimeOffset InstalledAt { get; private set; }

    /// <summary>Gets the user who installed it.</summary>
    public Guid? InstalledBy { get; private set; }

    /// <summary>Whether the plugin is installed (any status but UNINSTALLED).</summary>
    public bool IsInstalled => Status != PluginStatus.Uninstalled;

    /// <summary>Creates an ACTIVE plugin.</summary>
    /// <param name="manifest">The verified manifest.</param>
    /// <param name="manifestJson">The manifest text.</param>
    /// <param name="signature">The signature.</param>
    /// <param name="sourceId">The registry source.</param>
    /// <param name="baseUrl">The base URL of the service.</param>
    /// <param name="secretEncrypted">The signing secret, encrypted.</param>
    /// <param name="serviceUserId">Its service account.</param>
    /// <param name="apiKeyId">Its API key.</param>
    /// <param name="subscriptionId">Its subscription, if it declares events.</param>
    /// <param name="now">The current instant.</param>
    /// <param name="installedBy">Who installs it.</param>
    /// <returns>The plugin.</returns>
    public static Plugin Install(PluginManifest manifest, string manifestJson, string signature, Guid sourceId, string baseUrl, string secretEncrypted, Guid serviceUserId, Guid apiKeyId, Guid? subscriptionId, DateTimeOffset now, Guid? installedBy)
    {
        var plugin = new Plugin { Id = manifest.Id };
        plugin.Reinstall(manifest, manifestJson, signature, sourceId, baseUrl, secretEncrypted, serviceUserId, apiKeyId, subscriptionId, now, installedBy);
        return plugin;
    }

    /// <summary>Installs again an uninstalled plugin: the settings it kept stay.</summary>
    /// <param name="manifest">The verified manifest.</param>
    /// <param name="manifestJson">The manifest text.</param>
    /// <param name="signature">The signature.</param>
    /// <param name="sourceId">The registry source.</param>
    /// <param name="baseUrl">The base URL of the service.</param>
    /// <param name="secretEncrypted">The signing secret, encrypted.</param>
    /// <param name="serviceUserId">Its service account.</param>
    /// <param name="apiKeyId">Its API key.</param>
    /// <param name="subscriptionId">Its subscription, if it declares events.</param>
    /// <param name="now">The current instant.</param>
    /// <param name="installedBy">Who installs it.</param>
    public void Reinstall(PluginManifest manifest, string manifestJson, string signature, Guid sourceId, string baseUrl, string secretEncrypted, Guid serviceUserId, Guid apiKeyId, Guid? subscriptionId, DateTimeOffset now, Guid? installedBy)
    {
        PluginVersion = manifest.Version;
        Manifest = manifestJson;
        ManifestSignature = signature;
        SourceId = sourceId;
        BaseUrl = baseUrl;
        SecretEncrypted = secretEncrypted;
        ServiceUserId = serviceUserId;
        ApiKeyId = apiKeyId;
        SubscriptionId = subscriptionId;
        ConsecutiveHookTimeouts = 0;
        InstalledAt = now;
        InstalledBy = installedBy;
        Status = PluginStatus.Active;
    }

    /// <summary>Replaces the manifest by the one of a new version (account, key, secret and settings stay).</summary>
    /// <param name="manifest">The verified manifest.</param>
    /// <param name="manifestJson">The manifest text.</param>
    /// <param name="signature">The signature.</param>
    /// <param name="subscriptionId">The subscription after the upgrade (null when the new version declares no events).</param>
    public void Upgrade(PluginManifest manifest, string manifestJson, string signature, Guid? subscriptionId)
    {
        PluginVersion = manifest.Version;
        Manifest = manifestJson;
        ManifestSignature = signature;
        SubscriptionId = subscriptionId;
    }

    /// <summary>Stores the (already encrypted) settings.</summary>
    /// <param name="settingsEncrypted">The encrypted JSON.</param>
    public void SaveSettings(string settingsEncrypted) => SettingsEncrypted = settingsEncrypted;

    /// <summary>Switches the plugin on; it also recovers it from ERROR.</summary>
    public void Enable()
    {
        Status = PluginStatus.Active;
        ConsecutiveHookTimeouts = 0;
    }

    /// <summary>Switches the plugin off.</summary>
    public void Disable() => Status = PluginStatus.Disabled;

    /// <summary>Marks the plugin as failed.</summary>
    public void Fail() => Status = PluginStatus.Error;

    /// <summary>Marks the plugin uninstalled: the account, key and subscription are gone, the settings stay.</summary>
    public void Uninstall()
    {
        Status = PluginStatus.Uninstalled;
        ApiKeyId = null;
        SubscriptionId = null;
        ConsecutiveHookTimeouts = 0;
    }
}
