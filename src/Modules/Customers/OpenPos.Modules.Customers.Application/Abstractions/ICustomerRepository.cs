// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Application.Abstractions;

/// <summary>Persistence port of the customer aggregate.</summary>
public interface ICustomerRepository
{
    /// <summary>Starts tracking a new customer.</summary>
    /// <param name="customer">The customer to insert.</param>
    void Add(Customer customer);

    /// <summary>The customer (tracked), or null.</summary>
    /// <param name="id">The customer id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The customer, or <c>null</c> when it does not exist.</returns>
    Task<Customer?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Re-reads a tracked customer from the database, discarding what the context holds (used after taking locks).</summary>
    /// <param name="customer">The tracked customer.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the entity is current.</returns>
    Task ReloadAsync(Customer customer, CancellationToken cancellationToken);

    /// <summary>Whether a customer with the id exists.</summary>
    /// <param name="id">The customer id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><c>true</c> when the id is taken.</returns>
    Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>
    /// Transaction-scoped advisory locks on the unique values about to be written (sorted, so they cannot deadlock): two requests that
    /// create the same customer queue up and the second one finds the first one in <see cref="FindDuplicateAsync"/>.
    /// </summary>
    /// <param name="keys">The lock keys, see <c>CustomerInputNormalizer.LockKeys</c>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when every lock is held.</returns>
    Task LockKeysAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken);

    /// <summary>The other customer (not <paramref name="exceptId"/>) that holds the same document, phone or e-mail, or null.</summary>
    /// <param name="documentType">The document type to look for.</param>
    /// <param name="documentNumber">The document number to look for.</param>
    /// <param name="phoneE164">The phone to look for.</param>
    /// <param name="email">The e-mail to look for (compared in lower case).</param>
    /// <param name="exceptId">The customer being written, which is not a duplicate of itself.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The first collision found, or <c>null</c>.</returns>
    Task<CustomerDuplicate?> FindDuplicateAsync(string? documentType, string? documentNumber, string? phoneE164, string? email, Guid? exceptId, CancellationToken cancellationToken);

    /// <summary>Active customers whose search text contains every term, by name.</summary>
    /// <param name="terms">The terms from <see cref="CustomerSearchText.QueryTerms"/>.</param>
    /// <param name="limit">The maximum number of customers.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The matching customers ordered by name.</returns>
    Task<IReadOnlyList<Customer>> SearchAsync(IReadOnlyList<string> terms, int limit, CancellationToken cancellationToken);
}
