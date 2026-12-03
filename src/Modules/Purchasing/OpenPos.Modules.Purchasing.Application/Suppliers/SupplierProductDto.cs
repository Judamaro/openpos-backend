// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Application.Suppliers;

/// <summary>A variant a supplier sells, as returned by the API.</summary>
/// <param name="Id">Identifier of the relation.</param>
/// <param name="SupplierId">The supplier.</param>
/// <param name="VariantId">The variant.</param>
/// <param name="Sku">SKU of the variant.</param>
/// <param name="DisplayName">Display name of the variant.</param>
/// <param name="SupplierSku">The supplier's own SKU.</param>
/// <param name="LastCost">Unit cost of the last posted receipt.</param>
/// <param name="LastCostAt">Instant of the last posted receipt.</param>
/// <param name="IsPreferred">Whether the supplier is the preferred one for the variant.</param>
/// <param name="Version">Optimistic-concurrency version.</param>
public sealed record SupplierProductDto(
    Guid Id,
    Guid SupplierId,
    Guid VariantId,
    string Sku,
    string DisplayName,
    string? SupplierSku,
    [property: MoneyString] decimal? LastCost,
    DateTimeOffset? LastCostAt,
    bool IsPreferred,
    int Version);
