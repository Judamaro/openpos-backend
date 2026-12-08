// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Services;

/// <summary><see cref="ICustomerDirectory"/> over the module's own table.</summary>
/// <param name="db">The module's DbContext.</param>
internal sealed class CustomerDirectory(CustomersDbContext db) : ICustomerDirectory
{
    /// <inheritdoc />
    public async Task<CustomerSummary?> GetAsync(Guid customerId, CancellationToken cancellationToken = default) =>
        (await db.Customers.AsNoTracking().Where(customer => customer.Id == customerId).ToListAsync(cancellationToken)).Select(ToSummary).SingleOrDefault();

    /// <inheritdoc />
    public async Task<CustomerLockStatus> LockForSaleAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        var row = (await db.Customers
            .FromSqlInterpolated($"SELECT * FROM customers.customers WHERE id = {customerId} FOR KEY SHARE")
            .AsNoTracking()
            .ToListAsync(cancellationToken)).SingleOrDefault();
        return row is null ? CustomerLockStatus.Missing : row.IsArchived ? CustomerLockStatus.Archived : CustomerLockStatus.Active;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, CustomerSummary>> GetManyAsync(IEnumerable<Guid> customerIds, CancellationToken cancellationToken = default)
    {
        var ids = customerIds.Distinct().ToArray();
        if (ids.Length == 0)
        {
            return new Dictionary<Guid, CustomerSummary>();
        }

        var rows = await db.Customers.AsNoTracking().Where(customer => ids.Contains(customer.Id)).ToListAsync(cancellationToken);
        return rows.ToDictionary(customer => customer.Id, ToSummary);
    }

    private static CustomerSummary ToSummary(Customer customer) =>
        new(customer.Id, customer.FullName, customer.DocumentType, customer.DocumentNumber, customer.IsSystem, customer.IsAnonymized, customer.IsArchived);
}
