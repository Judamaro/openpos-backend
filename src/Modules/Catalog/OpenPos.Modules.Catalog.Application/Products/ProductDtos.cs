// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Security;
using OpenPos.Modules.Catalog.Domain;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Json;
using OpenPos.SharedKernel.ValueObjects;

namespace OpenPos.Modules.Catalog.Application.Products;

public sealed record BarcodeDto(string Code, string Symbology);

public sealed record VariantDto(
    Guid Id,
    string Sku,
    string? NameSuffix,
    [property: MoneyString] decimal Price,
    [property: MoneyString] decimal Cost,
    bool IsDefault,
    [property: QuantityString] decimal? LowStockThreshold,
    ItemStatus Status,
    IReadOnlyList<BarcodeDto> Barcodes,
    int Version) : IVersioned;

public sealed record ProductDto(
    Guid Id,
    Guid? CategoryId,
    string Name,
    string? Description,
    string? Brand,
    Guid? TaxProfileId,
    bool TrackStock,
    SellBy SellBy,
    string Uom,
    bool AllowZeroPrice,
    bool AllowNegativeStock,
    bool NoDiscount,
    Guid? ImageAssetId,
    ItemStatus Status,
    VariantDto Variant,
    DateTimeOffset UpdatedAt,
    int Version) : IVersioned;

public sealed record PriceHistoryDto(
    Guid Id,
    Guid VariantId,
    [property: MoneyString] decimal OldPrice,
    [property: MoneyString] decimal NewPrice,
    [property: MoneyString] decimal OldCost,
    [property: MoneyString] decimal NewCost,
    Guid? ChangedBy,
    DateTimeOffset ChangedAt,
    string? Reason);

public sealed record BarcodeInput([property: SensitiveDataExempt] string Code, string? Symbology);

public sealed record ProductListFilter(string? Query, ItemStatus? Status, Guid? CategoryId, int Limit, string? Cursor);
