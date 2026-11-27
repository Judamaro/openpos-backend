// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Modules.Customers.Domain;

namespace OpenPos.Modules.Customers.Application.Abstractions;

/// <summary>A customer that already uses a unique value: <paramref name="Field"/> is <c>document</c>, <c>phone</c> or <c>email</c>.</summary>
public sealed record CustomerDuplicate(Guid ExistingId, string Field);

public interface ICustomerRepository
{
    void Add(Customer customer);

    /// <summary>The customer (tracked), or null.</summary>
    Task<Customer?> GetAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Transaction-scoped advisory locks on the unique values about to be written (sorted, so they cannot deadlock): two requests that
    /// create the same customer queue up and the second one finds the first one in <see cref="FindDuplicateAsync"/>.
    /// </summary>
    Task LockKeysAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken);

    /// <summary>The other customer (not <paramref name="exceptId"/>) that holds the same document, phone or e-mail, or null.</summary>
    Task<CustomerDuplicate?> FindDuplicateAsync(string? documentType, string? documentNumber, string? phoneE164, string? email, Guid? exceptId, CancellationToken cancellationToken);

    /// <summary>Active customers whose search text contains every term, by name.</summary>
    Task<IReadOnlyList<Customer>> SearchAsync(IReadOnlyList<string> terms, int limit, CancellationToken cancellationToken);
}

public interface ICustomersUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);

    void SetExpectedVersion<TEntity>(TEntity entity, int expectedVersion)
        where TEntity : class, OpenPos.SharedKernel.Domain.IVersioned;

    void DiscardChanges();
}
