// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Domain;

/// <summary>Units of one variant bought by a customer (table <c>customer_product_stats</c>): the counter behind the top-5 products of CLI-02 RN-2.</summary>
public sealed class CustomerProductStat
{
    /// <summary>Required by Entity Framework Core.</summary>
    private CustomerProductStat()
    {
    }

    /// <summary>Gets the customer.</summary>
    public Guid CustomerId { get; private set; }

    /// <summary>Gets the variant.</summary>
    public Guid VariantId { get; private set; }

    /// <summary>Gets the SKU at the time of the latest purchase.</summary>
    public string Sku { get; private set; } = string.Empty;

    /// <summary>Gets the name at the time of the latest purchase.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets the units bought, voided sales excluded.</summary>
    public decimal Units { get; private set; }

    /// <summary>Gets when the row was last changed.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }
}
