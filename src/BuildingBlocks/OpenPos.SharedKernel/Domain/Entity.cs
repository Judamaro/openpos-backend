// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.SharedKernel.Domain;

/// <summary>Entity with identity equality and the standard audit columns.</summary>
public abstract class Entity<TId> : IAuditable, IEquatable<Entity<TId>>
    where TId : notnull
{
    public TId Id { get; protected set; } = default!;

    public DateTimeOffset CreatedAt { get; protected set; }

    public DateTimeOffset UpdatedAt { get; protected set; }

    public Guid? CreatedBy { get; protected set; }

    void IAuditable.StampCreated(DateTimeOffset now, Guid? actorId)
    {
        CreatedAt = now;
        UpdatedAt = now;
        CreatedBy = actorId;
    }

    void IAuditable.StampUpdated(DateTimeOffset now) => UpdatedAt = now;

    public bool Equals(Entity<TId>? other) =>
        other is not null
        && (ReferenceEquals(this, other)
            || (GetType() == other.GetType() && EqualityComparer<TId>.Default.Equals(Id, other.Id)));

    public override bool Equals(object? obj) => obj is Entity<TId> other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(GetType(), Id);

    public static bool operator ==(Entity<TId>? left, Entity<TId>? right) => Equals(left, right);

    public static bool operator !=(Entity<TId>? left, Entity<TId>? right) => !Equals(left, right);
}
