// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Domain;

/// <summary>
/// A variant a supplier sells (COM-01 RN-3): the supplier's own SKU, the last cost paid (maintained by goods receipts) and whether the supplier is the
/// preferred one for the variant. At most one supplier is preferred per variant.
/// </summary>
public sealed class SupplierProduct : AggregateRoot<Guid>
{
    /// <summary>The longest supplier SKU.</summary>
    public const int MaxSupplierSku = 40;

    /// <summary>Required by Entity Framework Core.</summary>
    private SupplierProduct()
    {
    }

    /// <summary>Gets the supplier.</summary>
    public Guid SupplierId { get; private set; }

    /// <summary>Gets the variant.</summary>
    public Guid VariantId { get; private set; }

    /// <summary>Gets the SKU the supplier uses for the variant, if any.</summary>
    public string? SupplierSku { get; private set; }

    /// <summary>Gets the unit cost of the last posted receipt, if any.</summary>
    public decimal? LastCost { get; private set; }

    /// <summary>Gets the instant of the last posted receipt, if any.</summary>
    public DateTimeOffset? LastCostAt { get; private set; }

    /// <summary>Gets a value indicating whether the supplier is the preferred one for the variant.</summary>
    public bool IsPreferred { get; private set; }

    /// <summary>Creates the relation.</summary>
    /// <param name="supplierId">The supplier.</param>
    /// <param name="variantId">The variant.</param>
    /// <param name="supplierSku">The supplier's SKU.</param>
    /// <param name="isPreferred">Whether it starts as the preferred supplier (the caller demotes the others with <see cref="MakePreferred"/>).</param>
    /// <returns>The relation, or a validation failure.</returns>
    public static Result<SupplierProduct> Create(Guid supplierId, Guid variantId, string? supplierSku, bool isPreferred)
    {
        var sku = string.IsNullOrWhiteSpace(supplierSku) ? null : supplierSku.Trim();
        return sku?.Length > MaxSupplierSku
            ? SupplierErrors.TooLong("supplier_sku", MaxSupplierSku)
            : new SupplierProduct { Id = Guid.CreateVersion7(), SupplierId = supplierId, VariantId = variantId, SupplierSku = sku, IsPreferred = isPreferred };
    }

    /// <summary>Changes the supplier SKU: null keeps it, an empty text clears it.</summary>
    /// <param name="supplierSku">The new SKU.</param>
    /// <returns>Success, or a validation failure.</returns>
    public Result SetSupplierSku(string? supplierSku)
    {
        if (supplierSku is null)
        {
            return Result.Success();
        }

        var sku = string.IsNullOrWhiteSpace(supplierSku) ? null : supplierSku.Trim();
        if (sku?.Length > MaxSupplierSku)
        {
            return SupplierErrors.TooLong("supplier_sku", MaxSupplierSku);
        }

        SupplierSku = sku;
        return Result.Success();
    }

    /// <summary>
    /// Makes this supplier the preferred one of the variant and demotes any other that was (COM-01 RN-3: a variant has at most one preferred supplier,
    /// the last one chosen wins).
    /// </summary>
    /// <param name="others">The other relations of the same variant.</param>
    /// <returns>The relations that lost the preference.</returns>
    public IReadOnlyList<SupplierProduct> MakePreferred(IEnumerable<SupplierProduct> others)
    {
        IsPreferred = true;
        var demoted = new List<SupplierProduct>();
        foreach (var other in others.Where(candidate => candidate.Id != Id && candidate.VariantId == VariantId && candidate.IsPreferred))
        {
            other.IsPreferred = false;
            demoted.Add(other);
        }

        return demoted;
    }

    /// <summary>Removes the preference.</summary>
    public void ClearPreferred() => IsPreferred = false;

    /// <summary>Records the cost of a posted receipt (COM-03 RN-6).</summary>
    /// <param name="cost">Unit cost of the receipt line.</param>
    /// <param name="at">Instant of the posting.</param>
    public void RecordCost(decimal cost, DateTimeOffset at)
    {
        LastCost = cost;
        LastCostAt = at;
    }

    /// <summary>Creates the relation that a receipt opens when the supplier had none for the variant.</summary>
    /// <param name="supplierId">The supplier.</param>
    /// <param name="variantId">The variant.</param>
    /// <param name="cost">Unit cost of the receipt line.</param>
    /// <param name="at">Instant of the posting.</param>
    /// <returns>The relation with its last cost.</returns>
    public static SupplierProduct FromReceipt(Guid supplierId, Guid variantId, decimal cost, DateTimeOffset at) =>
        new() { Id = Guid.CreateVersion7(), SupplierId = supplierId, VariantId = variantId, LastCost = cost, LastCostAt = at };
}
