// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Persistence.Repositories;

/// <summary>EF Core implementation of <see cref="ICustomerRepository"/> and <see cref="ICustomersUnitOfWork"/> over the Customers DbContext.</summary>
/// <param name="db">The module's DbContext.</param>
/// <param name="session">The database session of the request (advisory locks).</param>
internal sealed class CustomerRepository(CustomersDbContext db, IDbSession session) : ICustomerRepository, ICustomersUnitOfWork
{
    /// <inheritdoc />
    public void Add(Customer customer) => db.Customers.Add(customer);

    /// <inheritdoc />
    public Task<Customer?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Customers.SingleOrDefaultAsync(customer => customer.Id == id, cancellationToken);

    /// <inheritdoc />
    public Task ReloadAsync(Customer customer, CancellationToken cancellationToken) => db.Entry(customer).ReloadAsync(cancellationToken);

    /// <inheritdoc />
    public Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken) => db.Customers.AnyAsync(customer => customer.Id == id, cancellationToken);

    /// <inheritdoc />
    public async Task LockKeysAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken)
    {
        foreach (var key in keys.Order(StringComparer.Ordinal))
        {
            await session.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", new { key }, cancellationToken);
        }
    }

    /// <inheritdoc />
    public async Task<CustomerDuplicate?> FindDuplicateAsync(string? documentType, string? documentNumber, string? phoneE164, string? email, Guid? exceptId, CancellationToken cancellationToken)
    {
        if (documentType is not null && documentNumber is not null)
        {
            var id = await db.Customers.AsNoTracking()
                .Where(customer => customer.DocumentType == documentType && customer.DocumentNumber == documentNumber && (exceptId == null || customer.Id != exceptId))
                .Select(customer => (Guid?)customer.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (id is not null)
            {
                return new CustomerDuplicate(id.Value, "document");
            }
        }

        if (phoneE164 is not null)
        {
            var id = await db.Customers.AsNoTracking()
                .Where(customer => customer.PhoneE164 == phoneE164 && (exceptId == null || customer.Id != exceptId))
                .Select(customer => (Guid?)customer.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (id is not null)
            {
                return new CustomerDuplicate(id.Value, "phone");
            }
        }

        if (email is not null)
        {
            var id = await db.Customers.AsNoTracking()
                .Where(customer => customer.Email != null && customer.Email.ToLower() == email && (exceptId == null || customer.Id != exceptId))
                .Select(customer => (Guid?)customer.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (id is not null)
            {
                return new CustomerDuplicate(id.Value, "email");
            }
        }

        return null;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Customer>> SearchAsync(IReadOnlyList<string> terms, int limit, CancellationToken cancellationToken)
    {
        var query = db.Customers.AsNoTracking().Where(customer => customer.Status == CustomerStatus.Active);
        foreach (var term in terms)
        {
            var pattern = "%" + term.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
            query = query.Where(customer => EF.Functions.Like(customer.SearchText, pattern, "\\"));
        }

        return await query.OrderBy(customer => customer.FullName).ThenBy(customer => customer.Id).Take(limit).ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    /// <inheritdoc />
    public void SetExpectedVersion<TEntity>(TEntity entity, int expectedVersion)
        where TEntity : class, IVersioned =>
        db.SetExpectedVersion(entity, expectedVersion);

    /// <inheritdoc />
    public void DiscardChanges() => db.ChangeTracker.Clear();
}
