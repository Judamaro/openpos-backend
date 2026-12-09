// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Persistence.Repositories;

/// <summary>Row of the account query.</summary>
internal sealed class CreditAccountRow
{
    public Guid Id { get; set; }

    public bool IsSystem { get; set; }

    public string Status { get; set; } = string.Empty;

    public bool CreditEnabled { get; set; }

    public decimal CreditLimit { get; set; }

    public decimal Balance { get; set; }
}

/// <summary>Row of the customer list query.</summary>
internal sealed class CustomerBalanceDbRow
{
    public Guid Id { get; set; }

    public string FullName { get; set; } = string.Empty;

    public string? DocumentType { get; set; }

    public string? DocumentNumber { get; set; }

    public string? PhoneE164 { get; set; }

    public string? Email { get; set; }

    public bool CreditEnabled { get; set; }

    public decimal CreditLimit { get; set; }

    public decimal Balance { get; set; }
}

/// <summary><see cref="ICustomerCreditRepository"/>: EF Core for the ledger lines, Dapper for the lock, the balance and the list.</summary>
internal sealed class CustomerCreditRepository(CustomersDbContext db, IDbSession session) : ICustomerCreditRepository
{
    private const string BalanceSql =
        "coalesce((SELECT sum(CASE WHEN e.type IN ('CHARGE', 'ADJUSTMENT') THEN e.amount ELSE -e.amount END) FROM customers.customer_credit_entries e WHERE e.customer_id = c.id), 0)";

    /// <inheritdoc />
    public async Task<CreditAccount?> LockAccountAsync(Guid customerId, CancellationToken cancellationToken)
    {
        // The row lock first; the balance statement that follows starts after the lock is held, so it sees what a concurrent writer committed.
        var locked = await session.QueryFirstOrDefaultAsync<int?>("SELECT 1 FROM customers.customers WHERE id = @customerId FOR UPDATE", new { customerId }, cancellationToken);
        return locked is null ? null : await GetAccountAsync(customerId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<CreditAccount?> GetAccountAsync(Guid customerId, CancellationToken cancellationToken)
    {
        var row = await session.QueryFirstOrDefaultAsync<CreditAccountRow>(
            $"SELECT c.id, c.is_system, c.status, c.credit_enabled, c.credit_limit, {BalanceSql} AS balance FROM customers.customers c WHERE c.id = @customerId",
            new { customerId },
            cancellationToken);
        return row is null ? null : new CreditAccount(row.Id, row.IsSystem, row.Status == "ANONYMIZED", row.CreditEnabled, row.CreditLimit, row.Balance, row.Status == "ARCHIVED");
    }

    /// <inheritdoc />
    public Task<bool> HasEntriesAsync(Guid customerId, CancellationToken cancellationToken) =>
        db.CreditEntries.AsNoTracking().AnyAsync(entry => entry.CustomerId == customerId, cancellationToken);

    /// <inheritdoc />
    public void Add(CustomerCreditEntry entry) => db.CreditEntries.Add(entry);

    /// <inheritdoc />
    public Task<CustomerCreditEntry?> FindBySaleAsync(Guid saleId, CreditEntryType type, CancellationToken cancellationToken) =>
        db.CreditEntries.AsNoTracking().FirstOrDefaultAsync(entry => entry.SaleId == saleId && entry.Type == type, cancellationToken);

    /// <inheritdoc />
    public Task<CustomerCreditEntry?> GetPaymentAsync(Guid customerId, Guid paymentId, CancellationToken cancellationToken) =>
        db.CreditEntries.AsNoTracking().FirstOrDefaultAsync(entry => entry.Id == paymentId && entry.CustomerId == customerId && entry.Type == CreditEntryType.Payment, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<CustomerCreditEntry>> ListEntriesAsync(Guid customerId, long? afterSeq, int limit, CancellationToken cancellationToken)
    {
        // The seq identity is assigned under the row lock of the customer, so seq order is ledger order.
        var query = db.CreditEntries.AsNoTracking().Where(entry => entry.CustomerId == customerId);
        if (afterSeq is { } after)
        {
            query = query.Where(entry => entry.Seq < after);
        }

        return await query.OrderByDescending(entry => entry.Seq).Take(limit).ToListAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<decimal> GetBalanceAsync(Guid customerId, CancellationToken cancellationToken) =>
        (await GetAccountAsync(customerId, cancellationToken))?.Balance ?? 0m;

    /// <inheritdoc />
    public async Task<IReadOnlyList<CustomerBalanceRow>> ListCustomersAsync(CustomerListCriteria criteria, CancellationToken cancellationToken)
    {
        var parameters = new DynamicParameters();
        var where = new StringBuilder("c.status = 'ACTIVE' AND c.is_system = false");
        for (var i = 0; i < criteria.Terms.Count; i++)
        {
            var pattern = "%" + criteria.Terms[i].Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
            parameters.Add($"term{i}", pattern);
            where.Append(CultureInfo.InvariantCulture, $" AND c.search_text LIKE @term{i} ESCAPE '\\'");
        }

        if (criteria.AfterName is not null && criteria.AfterId is { } afterId)
        {
            parameters.Add("afterName", criteria.AfterName);
            parameters.Add("afterId", afterId);
            where.Append(" AND (c.full_name, c.id) > (@afterName, @afterId)");
        }

        var having = criteria.WithBalance ? "WHERE b.balance > 0" : string.Empty;
        parameters.Add("limit", criteria.Limit);
        var rows = await session.QueryAsync<CustomerBalanceDbRow>(
            $"""
            SELECT * FROM (
                SELECT c.id, c.full_name, c.document_type, c.document_number, c.phone_e164, c.email, c.credit_enabled, c.credit_limit, {BalanceSql} AS balance
                FROM customers.customers c
                WHERE {where}
            ) b
            {having}
            ORDER BY b.full_name, b.id
            LIMIT @limit
            """,
            parameters,
            cancellationToken);
        return [.. rows.Select(row => new CustomerBalanceRow(row.Id, row.FullName, row.DocumentType, row.DocumentNumber, row.PhoneE164, row.Email, row.CreditEnabled, row.CreditLimit, row.Balance))];
    }
}
