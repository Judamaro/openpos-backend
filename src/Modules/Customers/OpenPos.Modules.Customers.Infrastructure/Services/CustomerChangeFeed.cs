// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Services;

/// <summary><see cref="ICustomerChangeFeed"/> over the module's own table: customers ordered by <c>(updated_at, id)</c>.</summary>
/// <param name="db">The module's DbContext.</param>
internal sealed class CustomerChangeFeed(CustomersDbContext db) : ICustomerChangeFeed
{
    /// <inheritdoc />
    public async Task<SyncCustomerPage> ListChangedAsync(DateTimeOffset? since, Guid? afterId, int limit, DateTimeOffset? changedUpTo, CancellationToken cancellationToken = default)
    {
        var query = db.Customers.AsNoTracking().AsQueryable();
        if (since is { } instant)
        {
            var id = afterId ?? Guid.Empty;
            query = query.Where(customer => customer.UpdatedAt > instant || (customer.UpdatedAt == instant && customer.Id.CompareTo(id) > 0));
        }

        if (changedUpTo is { } upTo)
        {
            query = query.Where(customer => customer.UpdatedAt <= upTo);
        }

        var rows = await query.OrderBy(customer => customer.UpdatedAt).ThenBy(customer => customer.Id).Take(limit + 1).ToListAsync(cancellationToken);
        return new SyncCustomerPage(
            [.. rows.Take(limit).Select(customer => new SyncCustomer(
                customer.Id,
                customer.IsAnonymized ? Customer.AnonymizedName : customer.FullName,
                customer.DocumentType,
                customer.DocumentNumber,
                customer.PhoneE164,
                customer.Email,
                customer.IsSystem,
                customer.IsAnonymized,
                customer.UpdatedAt))],
            rows.Count > limit);
    }
}
