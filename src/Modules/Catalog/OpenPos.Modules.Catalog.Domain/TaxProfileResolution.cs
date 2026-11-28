// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>Resolution order of CFG-05 RN-3: product, category, ancestor categories, business default. The first non-null wins.</summary>
public static class TaxProfileResolution
{
    /// <summary>Finds the tax profile that applies to a product.</summary>
    /// <param name="productProfileId">The profile assigned to the product, if any.</param>
    /// <param name="categoryId">The category of the product, if any.</param>
    /// <param name="categories">The categories indexed by id.</param>
    /// <param name="defaultProfileId">The business default profile, if any.</param>
    /// <returns>The profile and where it came from, or null when nothing applies.</returns>
    public static (Guid ProfileId, TaxSource Source)? Resolve(
        Guid? productProfileId,
        Guid? categoryId,
        IReadOnlyDictionary<Guid, TaxCategoryNode> categories,
        Guid? defaultProfileId)
    {
        if (productProfileId is { } own)
        {
            return (own, TaxSource.Product);
        }

        var visited = new HashSet<Guid>();
        var current = categoryId;
        var first = true;
        while (current is { } id && visited.Add(id) && categories.TryGetValue(id, out var node))
        {
            if (node.TaxProfileId is { } profile)
            {
                return (profile, first ? TaxSource.Category : TaxSource.ParentCategory);
            }

            first = false;
            current = node.ParentId;
        }

        return defaultProfileId is { } fallback ? (fallback, TaxSource.Default) : null;
    }
}
