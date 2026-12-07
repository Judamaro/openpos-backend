// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Domain;

/// <summary>Maps the id a terminal generated for an entity to the id the server holds (a customer created offline that merged with an existing one).</summary>
public sealed class SyncIdAlias : AuditedRow
{
    /// <summary>The entity type of a customer alias.</summary>
    public const string CustomerType = "customer";

    /// <summary>Required by Entity Framework Core.</summary>
    private SyncIdAlias()
    {
    }

    /// <summary>Gets the type of entity, e.g. <c>customer</c>.</summary>
    public string EntityType { get; private set; } = string.Empty;

    /// <summary>Gets the id the terminal generated.</summary>
    public Guid ClientId { get; private set; }

    /// <summary>Gets the id of the entity on the server.</summary>
    public Guid ServerId { get; private set; }

    /// <summary>Creates an alias.</summary>
    /// <param name="entityType">The type of entity.</param>
    /// <param name="clientId">The id the terminal generated.</param>
    /// <param name="serverId">The id on the server.</param>
    /// <returns>The alias.</returns>
    public static SyncIdAlias Create(string entityType, Guid clientId, Guid serverId) =>
        new() { EntityType = entityType, ClientId = clientId, ServerId = serverId };
}
