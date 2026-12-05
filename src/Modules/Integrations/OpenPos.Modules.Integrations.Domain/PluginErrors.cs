// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Domain;

/// <summary>Catalog of the expected errors of the plugins (the codes are those of the spec of API-03).</summary>
public static class PluginErrors
{
    /// <summary>The plugin is not installed.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound() => Error.NotFound("Plugin not found");

    /// <summary>The registry source does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error SourceNotFound() => Error.NotFound("Registry source not found");

    /// <summary>The registry has no such plugin version.</summary>
    /// <param name="id">The plugin id.</param>
    /// <param name="version">The version.</param>
    /// <returns>NOT_FOUND.</returns>
    public static Error VersionNotFound(string id, string version) => Error.NotFound($"The registry has no version {version} of plugin {id}");

    /// <summary>The signature does not verify.</summary>
    /// <returns>PLUGIN_SIGNATURE_INVALID.</returns>
    public static Error SignatureInvalid() =>
        Error.From(ErrorCodes.PluginSignatureInvalid, detail: "The manifest signature does not verify with any trusted key of the registry source");

    /// <summary>The manifest is not the plugin that was asked for.</summary>
    /// <param name="reason">What differs.</param>
    /// <returns>VALIDATION_FAILED.</returns>
    public static Error ManifestMismatch(string reason) => Error.Validation("manifest", reason, "mismatch");

    /// <summary>The plugin does not support this core.</summary>
    /// <param name="range">The <c>core_compat</c> of the manifest.</param>
    /// <param name="core">The running version.</param>
    /// <returns>PLUGIN_INCOMPATIBLE.</returns>
    public static Error Incompatible(string range, string core) =>
        Error.From(ErrorCodes.PluginIncompatible, detail: $"The plugin supports core {range} and this is {core}");

    /// <summary>The plugin is installed already.</summary>
    /// <returns>PLUGIN_ALREADY_INSTALLED.</returns>
    public static Error AlreadyInstalled() => Error.From(ErrorCodes.PluginAlreadyInstalled, detail: "The plugin is already installed");

    /// <summary>The plugin asks for permissions it cannot have.</summary>
    /// <param name="denied">The offending codes.</param>
    /// <returns>PLUGIN_PERMISSION_DENIED listing them.</returns>
    public static Error PermissionDenied(IReadOnlyList<string> denied) =>
        Error.From(
            ErrorCodes.PluginPermissionDenied,
            detail: $"The plugin asks for permissions it cannot hold: {string.Join(", ", denied)}",
            errors: [.. denied.Select(code => new FieldError("permissions", "permission_denied", code))]);

    /// <summary>The webhook belongs to a plugin.</summary>
    /// <param name="pluginId">The owner.</param>
    /// <returns>PLUGIN_OWNED.</returns>
    public static Error Owned(string pluginId) => Error.From(ErrorCodes.PluginOwned, detail: $"The webhook belongs to plugin {pluginId}; manage the plugin instead");

    /// <summary>The settings do not satisfy the schema.</summary>
    /// <param name="errors">The problems by path.</param>
    /// <returns>PLUGIN_SETTINGS_INVALID.</returns>
    public static Error SettingsInvalid(IReadOnlyList<FieldError> errors) =>
        Error.From(ErrorCodes.PluginSettingsInvalid, detail: "The settings do not satisfy the settings schema of the plugin", errors: errors);

    /// <summary>The operation needs another status.</summary>
    /// <param name="detail">What is wrong.</param>
    /// <returns>INVALID_STATE.</returns>
    public static Error InvalidState(string detail) => Error.From(ErrorCodes.InvalidState, detail: detail);

    /// <summary>The registry could not be read.</summary>
    /// <param name="detail">What failed.</param>
    /// <returns>PROVIDER_UNAVAILABLE.</returns>
    public static Error RegistryUnavailable(string detail) => Error.From(ErrorCodes.ProviderUnavailable, detail: detail);

    /// <summary>A blocking hook did not answer in time.</summary>
    /// <param name="plugin">The plugin.</param>
    /// <returns>PLUGIN_HOOK_TIMEOUT.</returns>
    public static Error HookTimeout(string plugin) => Error.From(ErrorCodes.PluginHookTimeout, detail: $"Plugin {plugin} did not answer within {PluginLimits.HookTimeout.TotalSeconds:0} s");

    /// <summary>A blocking hook failed.</summary>
    /// <param name="plugin">The plugin.</param>
    /// <param name="reason">What failed.</param>
    /// <returns>PROVIDER_UNAVAILABLE.</returns>
    public static Error ProviderUnavailable(string plugin, string reason) => Error.From(ErrorCodes.ProviderUnavailable, detail: $"Plugin {plugin} failed: {reason}");

    /// <summary>The registry source is used by an installed plugin.</summary>
    /// <returns>VALIDATION_FAILED.</returns>
    public static Error SourceInUse() => Error.Validation("source", "an installed plugin still comes from this source", "in_use");
}
