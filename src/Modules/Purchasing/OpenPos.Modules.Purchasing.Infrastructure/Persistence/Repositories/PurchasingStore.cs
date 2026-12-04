// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Infrastructure.Persistence.Repositories;

/// <summary>Persistence of the Purchasing aggregates: row locks, numbering and loading. Everything shares the request transaction.</summary>
/// <param name="db">The module DbContext.</param>
/// <param name="session">The shared database session (Dapper and transaction).</param>
internal sealed class PurchasingStore(PurchasingDbContext db, IDbSession session) :
    ISupplierRepository,
    ISupplierProductRepository,
    IPurchaseOrderRepository,
    IGoodsReceiptRepository,
    IPurchasingUnitOfWork
{
    private const string OrderKind = "PO";
    private const string ReceiptKind = "GR";

    /// <inheritdoc />
    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    /// <inheritdoc />
    public void DiscardChanges() => db.ChangeTracker.Clear();

    /// <inheritdoc />
    public void Add(Supplier supplier) => db.Suppliers.Add(supplier);

    /// <inheritdoc />
    public void Remove(Supplier supplier) => db.Suppliers.Remove(supplier);

    /// <inheritdoc />
    public Task<Supplier?> GetAsync(Guid id, CancellationToken cancellationToken) => db.Suppliers.SingleOrDefaultAsync(supplier => supplier.Id == id, cancellationToken);

    /// <inheritdoc />
    public async Task<Supplier?> GetForUpdateAsync(Guid id, CancellationToken cancellationToken)
    {
        var locked = await session.QueryAsync<Guid>("SELECT id FROM purchasing.suppliers WHERE id = @id FOR UPDATE", new { id }, cancellationToken);
        return locked.Any() ? await db.Suppliers.SingleAsync(supplier => supplier.Id == id, cancellationToken) : null;
    }

    /// <inheritdoc />
    public async Task<Supplier?> GetSharedAsync(Guid id, CancellationToken cancellationToken)
    {
        var locked = await session.QueryAsync<Guid>("SELECT id FROM purchasing.suppliers WHERE id = @id FOR SHARE", new { id }, cancellationToken);
        return locked.Any() ? await db.Suppliers.AsNoTracking().SingleAsync(supplier => supplier.Id == id, cancellationToken) : null;
    }

    /// <inheritdoc />
    public async Task<bool> HasDocumentsAsync(Guid id, CancellationToken cancellationToken) =>
        await session.ExecuteScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM purchasing.purchase_orders WHERE supplier_id = @id) OR EXISTS (SELECT 1 FROM purchasing.goods_receipts WHERE supplier_id = @id)",
            new { id },
            cancellationToken);

    /// <inheritdoc />
    public async Task<string?> FindDuplicateFieldAsync(string? taxIdNormalized, string? code, Guid? exceptId, CancellationToken cancellationToken)
    {
        if (taxIdNormalized is not null
            && await db.Suppliers.AsNoTracking().AnyAsync(supplier => supplier.TaxIdNormalized == taxIdNormalized && supplier.Id != exceptId, cancellationToken))
        {
            return "tax_id";
        }

        return code is not null && await db.Suppliers.AsNoTracking().AnyAsync(supplier => supplier.Code == code && supplier.Id != exceptId, cancellationToken) ? "code" : null;
    }

    /// <inheritdoc />
    public void Add(SupplierProduct product) => db.SupplierProducts.Add(product);

    /// <inheritdoc />
    public void Remove(SupplierProduct product) => db.SupplierProducts.Remove(product);

    /// <inheritdoc />
    public async Task LockVariantsAsync(IEnumerable<Guid> variantIds, CancellationToken cancellationToken)
    {
        foreach (var variantId in variantIds.Distinct().Order())
        {
            await session.ExecuteAsync("SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", new { key = $"purchasing.variant:{variantId}" }, cancellationToken);
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SupplierProduct>> ListOfSupplierAsync(Guid supplierId, CancellationToken cancellationToken) =>
        await db.SupplierProducts.Where(product => product.SupplierId == supplierId).ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<SupplierProduct>> ListOfVariantsAsync(IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken) =>
        await db.SupplierProducts.Where(product => variantIds.Contains(product.VariantId)).ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<SupplierProduct>> FindAsync(Guid supplierId, IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken) =>
        await db.SupplierProducts.Where(product => product.SupplierId == supplierId && variantIds.Contains(product.VariantId)).ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, decimal>> GetLastCostsAsync(Guid supplierId, IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken) =>
        await db.SupplierProducts.AsNoTracking()
            .Where(product => product.SupplierId == supplierId && variantIds.Contains(product.VariantId) && product.LastCost != null)
            .ToDictionaryAsync(product => product.VariantId, product => product.LastCost!.Value, cancellationToken);

    /// <inheritdoc />
    public void Add(PurchaseOrder order) => db.PurchaseOrders.Add(order);

    /// <inheritdoc />
    async Task<PurchaseOrder?> IPurchaseOrderRepository.GetForUpdateAsync(Guid id, CancellationToken cancellationToken)
    {
        var locked = await session.QueryAsync<Guid>("SELECT id FROM purchasing.purchase_orders WHERE id = @id FOR UPDATE", new { id }, cancellationToken);
        return locked.Any() ? await db.PurchaseOrders.Include(order => order.Lines).SingleAsync(order => order.Id == id, cancellationToken) : null;
    }

    /// <inheritdoc />
    async Task<PurchaseOrder?> IPurchaseOrderRepository.GetSharedAsync(Guid id, CancellationToken cancellationToken)
    {
        var locked = await session.QueryAsync<Guid>("SELECT id FROM purchasing.purchase_orders WHERE id = @id FOR SHARE", new { id }, cancellationToken);
        return locked.Any() ? await db.PurchaseOrders.AsNoTracking().Include(order => order.Lines).SingleAsync(order => order.Id == id, cancellationToken) : null;
    }

    /// <inheritdoc />
    Task<long> IPurchaseOrderRepository.NextNumberAsync(CancellationToken cancellationToken) => NextAsync(OrderKind, cancellationToken);

    /// <inheritdoc />
    public void Add(GoodsReceipt receipt) => db.GoodsReceipts.Add(receipt);

    /// <inheritdoc />
    public async Task<(Guid? PurchaseOrderId, bool Exists)> PeekAsync(Guid id, CancellationToken cancellationToken)
    {
        var rows = (await session.QueryAsync<Guid?>("SELECT purchase_order_id FROM purchasing.goods_receipts WHERE id = @id", new { id }, cancellationToken)).ToList();
        return rows.Count == 0 ? (null, false) : (rows[0], true);
    }

    /// <inheritdoc />
    async Task<GoodsReceipt?> IGoodsReceiptRepository.GetForUpdateAsync(Guid id, CancellationToken cancellationToken)
    {
        var locked = await session.QueryAsync<Guid>("SELECT id FROM purchasing.goods_receipts WHERE id = @id FOR UPDATE", new { id }, cancellationToken);
        return locked.Any() ? await db.GoodsReceipts.Include(receipt => receipt.Lines).SingleAsync(receipt => receipt.Id == id, cancellationToken) : null;
    }

    /// <inheritdoc />
    Task<long> IGoodsReceiptRepository.NextNumberAsync(CancellationToken cancellationToken) => NextAsync(ReceiptKind, cancellationToken);

    private async Task<long> NextAsync(string kind, CancellationToken cancellationToken) =>
        await session.ExecuteScalarAsync<long>(
            """
            INSERT INTO purchasing.document_counters (kind, last_number) VALUES (@kind, 1)
            ON CONFLICT (kind) DO UPDATE SET last_number = document_counters.last_number + 1
            RETURNING last_number
            """,
            new { kind },
            cancellationToken);
}
