// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Modules.Customers.Application.Abstractions;
using OpenPos.Modules.Customers.Domain;
using OpenPos.SharedKernel.Domain;

namespace OpenPos.Modules.Customers.Infrastructure.Persistence.Repositories;

internal sealed class CustomerRepository(CustomersDbContext db, IDbSession session) : ICustomerRepository, ICustomersUnitOfWork
{
    public void Add(Customer customer) => db.Customers.Add(customer);

    public Task<Customer?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        db.Customers.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);

    public Task<bool> ExistsAsync(Guid id, CancellationToken cancellationToken) => db.Customers.AnyAsync(c => c.Id == id, cancellationToken);

    public async Task LockKeysAsync(IReadOnlyCollection<string> keys, CancellationToken cancellationToken)
    {
        foreach (var key in keys.Order(StringComparer.Ordinal))
        {
            await session.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", new { key }, cancellationToken);
        }
    }

    public async Task<CustomerDuplicate?> FindDuplicateAsync(string? documentType, string? documentNumber, string? phoneE164, string? email, Guid? exceptId, CancellationToken cancellationToken)
    {
        if (documentType is not null && documentNumber is not null)
        {
            var id = await db.Customers.AsNoTracking()
                .Where(c => c.DocumentType == documentType && c.DocumentNumber == documentNumber && (exceptId == null || c.Id != exceptId))
                .Select(c => (Guid?)c.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (id is not null)
            {
                return new CustomerDuplicate(id.Value, "document");
            }
        }

        if (phoneE164 is not null)
        {
            var id = await db.Customers.AsNoTracking()
                .Where(c => c.PhoneE164 == phoneE164 && (exceptId == null || c.Id != exceptId))
                .Select(c => (Guid?)c.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (id is not null)
            {
                return new CustomerDuplicate(id.Value, "phone");
            }
        }

        if (email is not null)
        {
            var id = await db.Customers.AsNoTracking()
                .Where(c => c.Email != null && c.Email.ToLower() == email && (exceptId == null || c.Id != exceptId))
                .Select(c => (Guid?)c.Id)
                .FirstOrDefaultAsync(cancellationToken);
            if (id is not null)
            {
                return new CustomerDuplicate(id.Value, "email");
            }
        }

        return null;
    }

    public async Task<IReadOnlyList<Customer>> SearchAsync(IReadOnlyList<string> terms, int limit, CancellationToken cancellationToken)
    {
        var query = db.Customers.AsNoTracking().Where(c => c.Status == CustomerStatus.Active);
        foreach (var term in terms)
        {
            var pattern = "%" + term.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
            query = query.Where(c => EF.Functions.Like(c.SearchText, pattern, "\\"));
        }

        return await query.OrderBy(c => c.FullName).ThenBy(c => c.Id).Take(limit).ToListAsync(cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    public void SetExpectedVersion<TEntity>(TEntity entity, int expectedVersion)
        where TEntity : class, IVersioned =>
        db.SetExpectedVersion(entity, expectedVersion);

    public void DiscardChanges() => db.ChangeTracker.Clear();
}
