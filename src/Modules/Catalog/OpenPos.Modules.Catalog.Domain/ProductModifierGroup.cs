// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>Assignment of a modifier group to a product; <see cref="SortOrder"/> is the order of presentation.</summary>
public sealed class ProductModifierGroup : AuditedRow
{
    /// <summary>Required by Entity Framework Core.</summary>
    private ProductModifierGroup()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="ProductModifierGroup" /> class.</summary>
    /// <param name="productId">The product.</param>
    /// <param name="groupId">The group.</param>
    /// <param name="sortOrder">The position among the groups of the product.</param>
    public ProductModifierGroup(Guid productId, Guid groupId, int sortOrder)
    {
        ProductId = productId;
        GroupId = groupId;
        SortOrder = sortOrder;
    }

    /// <summary>Gets the product.</summary>
    public Guid ProductId { get; private set; }

    /// <summary>Gets the group.</summary>
    public Guid GroupId { get; private set; }

    /// <summary>Gets the position among the groups of the product.</summary>
    public int SortOrder { get; set; }
}
