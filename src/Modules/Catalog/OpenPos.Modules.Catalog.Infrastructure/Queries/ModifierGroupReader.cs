// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Queries;

/// <summary>Reads the active modifier groups of products with their active options (shared by the product reads, the POS and the Sales contract).</summary>
internal static class ModifierGroupReader
{
    private sealed class Row
    {
        public Guid ProductId { get; set; }

        public Guid GroupId { get; set; }

        public string GroupName { get; set; } = string.Empty;

        public int MinSelect { get; set; }

        public int MaxSelect { get; set; }

        public int GroupVersion { get; set; }

        public Guid OptionId { get; set; }

        public string OptionName { get; set; } = string.Empty;

        public decimal PriceDelta { get; set; }

        public Guid? ConsumesVariantId { get; set; }

        public decimal? ConsumesQuantity { get; set; }

        public int OptionSortOrder { get; set; }
    }

    /// <summary>Loads the groups of the products, indexed by product. Archived groups and options are left out; a group with no active option is left out too.</summary>
    /// <param name="session">The database session.</param>
    /// <param name="productIds">The products.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The groups by product, in presentation order.</returns>
    public static async Task<Dictionary<Guid, IReadOnlyList<ModifierGroupDto>>> LoadAsync(IDbSession session, IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken)
    {
        var rows = await LoadRowsAsync(session, productIds, cancellationToken);
        return rows
            .GroupBy(row => row.ProductId)
            .ToDictionary(
                product => product.Key,
                product => (IReadOnlyList<ModifierGroupDto>)[.. product
                    .GroupBy(row => row.GroupId)
                    .Select(group => new ModifierGroupDto(
                        group.Key,
                        group.First().GroupName,
                        group.First().MinSelect,
                        group.First().MaxSelect,
                        ItemStatus.Active,
                        [.. group.OrderBy(row => row.OptionSortOrder).ThenBy(row => row.OptionId).Select(row => new ModifierOptionDto(row.OptionId, row.OptionName, row.PriceDelta, row.ConsumesVariantId, row.ConsumesQuantity, row.OptionSortOrder, ItemStatus.Active))],
                        group.First().GroupVersion))]);
    }

    /// <summary>Loads the groups of a product for the Sales contract.</summary>
    /// <param name="session">The database session.</param>
    /// <param name="productId">The product.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The groups in presentation order.</returns>
    public static async Task<IReadOnlyList<ModifierGroupInfo>> LoadInfoAsync(IDbSession session, Guid productId, CancellationToken cancellationToken)
    {
        var groups = await LoadAsync(session, [productId], cancellationToken);
        return groups.TryGetValue(productId, out var list)
            ? [.. list.Select(group => new ModifierGroupInfo(
                group.Id,
                group.Name,
                group.MinSelect,
                group.MaxSelect,
                [.. group.Options.Select(option => new ModifierOptionInfo(option.Id, group.Id, option.Name, option.PriceDelta, option.ConsumesVariantId, option.ConsumesQuantity, true))]))]
            : [];
    }

    private static async Task<List<Row>> LoadRowsAsync(IDbSession session, IReadOnlyCollection<Guid> productIds, CancellationToken cancellationToken)
    {
        if (productIds.Count == 0)
        {
            return [];
        }

        // product_modifier_groups.sort_order orders the groups; ordering the rows keeps the group order stable when grouping.
        return (await session.QueryAsync<Row>(
            """
            SELECT pg.product_id, g.id AS group_id, g.name AS group_name, g.min_select, g.max_select, g.version AS group_version,
                   o.id AS option_id, o.name AS option_name, o.price_delta, o.consumes_variant_id, o.consumes_quantity, o.sort_order AS option_sort_order
              FROM catalog.product_modifier_groups pg
              JOIN catalog.modifier_groups g ON g.id = pg.group_id AND g.status = 'ACTIVE'
              JOIN catalog.modifier_options o ON o.group_id = g.id AND o.status = 'ACTIVE'
             WHERE pg.product_id = ANY(@ids)
             ORDER BY pg.product_id, pg.sort_order, g.id
            """,
            new { ids = productIds.ToArray() },
            cancellationToken)).ToList();
    }
}
