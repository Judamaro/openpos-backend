// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Domain;

/// <summary>A hook operation a plugin implements.</summary>
/// <param name="Blocking">Whether the core operation waits for the answer and fails when the plugin does not answer (a non-blocking failure is only logged).</param>
public sealed record HookOperation(bool Blocking);

/// <summary>The parsed <c>plugin.json</c> of a plugin (API-03).</summary>
/// <param name="Id">Reverse-domain identifier.</param>
/// <param name="Name">Display name.</param>
/// <param name="Version">The SemVer version.</param>
/// <param name="Author">Author.</param>
/// <param name="License">License.</param>
/// <param name="Homepage">Home page, if any.</param>
/// <param name="Description">Description, if any.</param>
/// <param name="CoreCompat">The <c>core_compat</c> range as written.</param>
/// <param name="Permissions">The permission codes it requests.</param>
/// <param name="Events">The event types and patterns it subscribes to.</param>
/// <param name="EventsPath">Where the events are delivered, relative to the base URL.</param>
/// <param name="Hooks">The contracts it implements: contract, then operation.</param>
/// <param name="SettingsSchema">The JSON Schema of its settings as JSON text, or null.</param>
/// <param name="UiExtensions">The free-form <c>ui_extensions</c> as JSON text, or null.</param>
public sealed record PluginManifest(
    string Id,
    string Name,
    string Version,
    string Author,
    string License,
    string? Homepage,
    string? Description,
    string CoreCompat,
    IReadOnlyList<string> Permissions,
    IReadOnlyList<string> Events,
    string EventsPath,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, HookOperation>> Hooks,
    string? SettingsSchema,
    string? UiExtensions)
{
    /// <summary>Finds a hook operation.</summary>
    /// <param name="contract">The contract (<c>Diagnostics</c>).</param>
    /// <param name="operation">The operation (<c>ping</c>).</param>
    /// <returns>The operation, or null when the plugin does not implement it.</returns>
    public HookOperation? FindHook(string contract, string operation) =>
        Hooks.TryGetValue(contract, out var operations) && operations.TryGetValue(operation, out var found) ? found : null;

    /// <summary>Whether the plugin implements a contract (at least one of its operations).</summary>
    /// <param name="contract">The contract.</param>
    /// <returns>True when the manifest lists it.</returns>
    public bool ImplementsContract(string contract) => Hooks.ContainsKey(contract);
}
