// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Application.Abstractions;

/// <summary>Persistence port of the plugin aggregate.</summary>
public interface IPluginRepository
{
    /// <summary>Tracks a new plugin.</summary>
    /// <param name="plugin">The plugin to insert.</param>
    void Add(Plugin plugin);

    /// <summary>Marks a plugin for deletion (purge).</summary>
    /// <param name="plugin">The plugin to delete.</param>
    void Remove(Plugin plugin);

    /// <summary>Loads a plugin (tracked), whatever its status.</summary>
    /// <param name="id">The plugin id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The plugin, or null.</returns>
    Task<Plugin?> GetAsync(string id, CancellationToken cancellationToken);

    /// <summary>Takes <c>SELECT ... FOR UPDATE</c> on the row of a plugin and loads it (tracked), so edits queue up.</summary>
    /// <param name="id">The plugin id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The plugin, or null.</returns>
    Task<Plugin?> GetForUpdateAsync(string id, CancellationToken cancellationToken);

    /// <summary>Lists the plugins, uninstalled ones included, by id.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The plugins.</returns>
    Task<IReadOnlyList<Plugin>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Whether an installed (not uninstalled) plugin comes from a registry source.</summary>
    /// <param name="sourceId">The source.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True when one does.</returns>
    Task<bool> AnyInstalledFromAsync(Guid sourceId, CancellationToken cancellationToken);

    /// <summary>Persists the tracked changes.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the changes are saved.</returns>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>Persistence port of the registry sources.</summary>
public interface IPluginRegistrySourceRepository
{
    /// <summary>Tracks a new source.</summary>
    /// <param name="source">The source to insert.</param>
    void Add(PluginRegistrySource source);

    /// <summary>Marks a source for deletion.</summary>
    /// <param name="source">The source to delete.</param>
    void Remove(PluginRegistrySource source);

    /// <summary>Loads a source (tracked).</summary>
    /// <param name="id">The source id.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The source, or null.</returns>
    Task<PluginRegistrySource?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Lists the sources by name.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The sources.</returns>
    Task<IReadOnlyList<PluginRegistrySource>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Persists the tracked changes.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task that completes when the changes are saved.</returns>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
