// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel.Domain;

/// <summary>Entity with identity equality and the standard audit columns.</summary>
/// <typeparam name="TId">Type of the entity identifier.</typeparam>
public abstract class Entity<TId> : IAuditable, IEquatable<Entity<TId>>
    where TId : notnull
{
    /// <summary>Gets the entity identifier; two entities of the same type are equal when their identifiers are equal.</summary>
    public TId Id { get; protected set; } = default!;

    /// <inheritdoc />
    public DateTimeOffset CreatedAt { get; protected set; }

    /// <inheritdoc />
    public DateTimeOffset UpdatedAt { get; protected set; }

    /// <inheritdoc />
    public Guid? CreatedBy { get; protected set; }

    /// <summary>Determines whether two entities are equal.</summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <returns>True when both are the same entity (same type and identifier).</returns>
    public static bool operator ==(Entity<TId>? left, Entity<TId>? right) => Equals(left, right);

    /// <summary>Determines whether two entities are different.</summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <returns>True when the operands are not the same entity.</returns>
    public static bool operator !=(Entity<TId>? left, Entity<TId>? right) => !Equals(left, right);

    /// <inheritdoc />
    public bool Equals(Entity<TId>? other) =>
        other is not null
        && (ReferenceEquals(this, other)
            || (GetType() == other.GetType() && EqualityComparer<TId>.Default.Equals(Id, other.Id)));

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is Entity<TId> other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(GetType(), Id);

    /// <inheritdoc />
    void IAuditable.StampCreated(DateTimeOffset now, Guid? actorId)
    {
        CreatedAt = now;
        UpdatedAt = now;
        CreatedBy = actorId;
    }

    /// <inheritdoc />
    void IAuditable.StampUpdated(DateTimeOffset now) => UpdatedAt = now;
}
