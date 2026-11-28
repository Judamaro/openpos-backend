// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel.Domain;

/// <summary>Aggregate root: collects domain events and carries the optimistic-concurrency <see cref="Version"/>.</summary>
/// <typeparam name="TId">Type of the aggregate identifier.</typeparam>
public abstract class AggregateRoot<TId> : Entity<TId>, IVersioned
    where TId : notnull
{
    private readonly List<IDomainEvent> _domainEvents = [];

    /// <summary>Gets the optimistic-concurrency token. Incremented by the persistence layer on every update.</summary>
    public int Version { get; protected set; }

    /// <summary>Gets the domain events raised since the aggregate was loaded or the events were last cleared.</summary>
    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents;

    /// <summary>Clears the collected domain events once they have been dispatched.</summary>
    public void ClearDomainEvents() => _domainEvents.Clear();

    /// <summary>Compares the version sent by the client (<c>If-Match</c>) with the loaded one.</summary>
    /// <param name="expectedVersion">Version the client believes the aggregate has.</param>
    /// <returns>Success when the versions match; a <see cref="ErrorCodes.VersionMismatch"/> failure otherwise.</returns>
    public Result EnsureVersion(int expectedVersion) =>
        Version == expectedVersion
            ? Result.Success()
            : Result.Failure(Error.From(ErrorCodes.VersionMismatch, detail: $"expected {expectedVersion}, current {Version}"));

    /// <summary>Records a domain event to be dispatched when the aggregate is persisted.</summary>
    /// <param name="domainEvent">Event raised by the aggregate.</param>
    protected void Raise(IDomainEvent domainEvent) => _domainEvents.Add(domainEvent);
}
