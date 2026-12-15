// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Persistence;

/// <summary>EF Core implementation of <see cref="ISyncStore"/>.</summary>
/// <param name="db">The Sync context.</param>
/// <param name="session">The database session of the scope (set-based updates).</param>
internal sealed class SyncStore(SyncDbContext db, IDbSession session) : ISyncStore
{
    /// <inheritdoc />
    public Task<SyncOperation?> FindOperationAsync(Guid opId, CancellationToken cancellationToken) =>
        db.Operations.AsNoTracking().SingleOrDefaultAsync(operation => operation.Id == opId, cancellationToken);

    /// <inheritdoc />
    public async Task<Guid?> ResolveAliasAsync(string entityType, Guid clientId, CancellationToken cancellationToken)
    {
        Guid? resolved = null;
        var current = clientId;
        for (var hop = 0; hop < SyncLimits.MaxAliasDepth; hop++)
        {
            var next = await db.Aliases.AsNoTracking()
                .Where(alias => alias.EntityType == entityType && alias.ClientId == current)
                .Select(alias => (Guid?)alias.ServerId)
                .SingleOrDefaultAsync(cancellationToken);
            if (next is not { } id || id == clientId)
            {
                break;
            }

            resolved = current = id;
        }

        return resolved;
    }

    /// <inheritdoc />
    public async Task RepointAliasesAsync(string entityType, Guid fromServerId, Guid toServerId, CancellationToken cancellationToken) =>
        await session.ExecuteAsync(
            "UPDATE sync.sync_id_aliases SET server_id = @toServerId, updated_at = now(), version = version + 1 WHERE entity_type = @entityType AND server_id = @fromServerId",
            new { entityType, fromServerId, toServerId },
            cancellationToken);

    /// <inheritdoc />
    public async Task PointAliasAsync(string entityType, Guid clientId, Guid serverId, CancellationToken cancellationToken) =>
        await session.ExecuteAsync(
            "UPDATE sync.sync_id_aliases SET server_id = @serverId, updated_at = now(), version = version + 1 WHERE entity_type = @entityType AND client_id = @clientId AND server_id <> @serverId",
            new { entityType, clientId, serverId },
            cancellationToken);

    /// <inheritdoc />
    public void Add(SyncOperation operation) => db.Operations.Add(operation);

    /// <inheritdoc />
    public void Add(SyncIdAlias alias) => db.Aliases.Add(alias);

    /// <inheritdoc />
    public void Add(SyncConflict conflict) => db.Conflicts.Add(conflict);

    /// <inheritdoc />
    public Task<SyncConflict?> FindConflictAsync(Guid id, CancellationToken cancellationToken) =>
        db.Conflicts.AsTracking().SingleOrDefaultAsync(conflict => conflict.Id == id, cancellationToken);

    /// <inheritdoc />
    public void SetExpectedVersion(SyncConflict conflict, int expectedVersion) => db.SetExpectedVersion(conflict, expectedVersion);

    /// <inheritdoc />
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
