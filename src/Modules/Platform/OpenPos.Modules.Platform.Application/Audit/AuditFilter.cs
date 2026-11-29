// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Audit;

/// <summary>Filters of the audit queries (SEG-01 RN-6): actor, action, entity and range. Every filter is optional.</summary>
/// <param name="ActorId">Only entries of this actor.</param>
/// <param name="Action">Only entries with this exact action (<c>module.resource.action</c>).</param>
/// <param name="EntityType">Only entries about this entity type.</param>
/// <param name="EntityId">Only entries about this entity.</param>
/// <param name="From">Inclusive lower bound of the entry timestamp.</param>
/// <param name="To">Inclusive upper bound of the entry timestamp.</param>
public sealed record AuditFilter(Guid? ActorId, string? Action, string? EntityType, string? EntityId, DateTimeOffset? From, DateTimeOffset? To)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    /// <summary>Serializes the filter as the parameters stored with an audit export job.</summary>
    /// <returns>The JSON.</returns>
    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>Reads the parameters of an audit export job.</summary>
    /// <param name="json">The JSON written by <see cref="ToJson"/>.</param>
    /// <returns>The filter.</returns>
    public static AuditFilter FromJson(string json) => JsonSerializer.Deserialize<AuditFilter>(json, Json) ?? new AuditFilter(null, null, null, null, null, null);
}
