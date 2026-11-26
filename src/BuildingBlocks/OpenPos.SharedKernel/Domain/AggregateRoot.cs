// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Results;

namespace OpenPos.SharedKernel.Domain;

/// <summary>Aggregate root: collects domain events and carries the optimistic-concurrency <see cref="Version"/>.</summary>
public abstract class AggregateRoot<TId> : Entity<TId>, IVersioned
    where TId : notnull
{
    private readonly List<IDomainEvent> _domainEvents = [];

    /// <summary>Optimistic-concurrency token. Incremented by the persistence layer on every update.</summary>
    public int Version { get; protected set; }

    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents;

    protected void Raise(IDomainEvent domainEvent) => _domainEvents.Add(domainEvent);

    public void ClearDomainEvents() => _domainEvents.Clear();

    /// <summary>Compares the version sent by the client (<c>If-Match</c>) with the loaded one.</summary>
    public Result EnsureVersion(int expectedVersion) =>
        Version == expectedVersion
            ? Result.Success()
            : Result.Failure(Error.From(ErrorCodes.VersionMismatch, detail: $"expected {expectedVersion}, current {Version}"));
}
