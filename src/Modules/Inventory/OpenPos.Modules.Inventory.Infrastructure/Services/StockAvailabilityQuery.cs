// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Modules.Inventory.Contracts;

namespace OpenPos.Modules.Inventory.Infrastructure.Services;

/// <summary>Available stock (on_hand minus reserved) per variant for the POS search. Variants without a stock row are omitted.</summary>
internal sealed class StockAvailabilityQuery(IDbSession session) : IStockAvailabilityQuery
{
    public async Task<IReadOnlyDictionary<Guid, decimal>> GetAvailableAsync(Guid branchId, IReadOnlyCollection<Guid> variantIds, CancellationToken cancellationToken = default)
    {
        if (variantIds.Count == 0)
        {
            return new Dictionary<Guid, decimal>();
        }

        var rows = await session.QueryAsync<Row>(
            "SELECT variant_id, on_hand - reserved AS available FROM inventory.stock_levels WHERE branch_id = @branchId AND variant_id = ANY(@ids)",
            new { branchId, ids = variantIds.ToArray() },
            cancellationToken);
        return rows.ToDictionary(r => r.VariantId, r => r.Available);
    }

    private sealed class Row
    {
        public Guid VariantId { get; set; }

        public decimal Available { get; set; }
    }
}
