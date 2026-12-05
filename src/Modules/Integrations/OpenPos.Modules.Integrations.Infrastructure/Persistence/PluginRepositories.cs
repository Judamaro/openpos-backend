// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Persistence;

/// <summary>Persistence of the plugins over the module DbContext and the shared request transaction.</summary>
/// <param name="db">The module DbContext.</param>
/// <param name="session">The shared database session (row locks).</param>
internal sealed class PluginRepository(IntegrationsDbContext db, IDbSession session) : IPluginRepository
{
    /// <inheritdoc />
    public void Add(Plugin plugin) => db.Plugins.Add(plugin);

    /// <inheritdoc />
    public void Remove(Plugin plugin) => db.Plugins.Remove(plugin);

    /// <inheritdoc />
    public Task<Plugin?> GetAsync(string id, CancellationToken cancellationToken) =>
        db.Plugins.SingleOrDefaultAsync(plugin => plugin.Id == id, cancellationToken);

    /// <inheritdoc />
    public async Task<Plugin?> GetForUpdateAsync(string id, CancellationToken cancellationToken)
    {
        var locked = await session.QueryAsync<string>("SELECT id FROM integrations.plugins WHERE id = @id FOR UPDATE", new { id }, cancellationToken);
        return locked.Any() ? await db.Plugins.SingleAsync(plugin => plugin.Id == id, cancellationToken) : null;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Plugin>> ListAsync(CancellationToken cancellationToken) =>
        await db.Plugins.OrderBy(plugin => plugin.Id).ToListAsync(cancellationToken);

    /// <inheritdoc />
    public Task<bool> AnyInstalledFromAsync(Guid sourceId, CancellationToken cancellationToken) =>
        db.Plugins.AnyAsync(plugin => plugin.SourceId == sourceId && plugin.Status != PluginStatus.Uninstalled, cancellationToken);

    /// <inheritdoc />
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

/// <summary>Persistence of the registry sources.</summary>
/// <param name="db">The module DbContext.</param>
internal sealed class PluginRegistrySourceRepository(IntegrationsDbContext db) : IPluginRegistrySourceRepository
{
    /// <inheritdoc />
    public void Add(PluginRegistrySource source) => db.PluginRegistrySources.Add(source);

    /// <inheritdoc />
    public void Remove(PluginRegistrySource source) => db.PluginRegistrySources.Remove(source);

    /// <inheritdoc />
    public Task<PluginRegistrySource?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.PluginRegistrySources.SingleOrDefaultAsync(source => source.Id == id, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<PluginRegistrySource>> ListAsync(CancellationToken cancellationToken) =>
        await db.PluginRegistrySources.OrderBy(source => source.Name).ToListAsync(cancellationToken);

    /// <inheritdoc />
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
