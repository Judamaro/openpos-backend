// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Application.Abstractions.Pagination;
using OpenPos.Application.Abstractions.Security;
using OpenPos.Modules.Catalog.Application.Abstractions;
using OpenPos.Modules.Catalog.Contracts;
using OpenPos.Modules.Inventory.Contracts;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Json;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.ValueObjects;

namespace OpenPos.Modules.Catalog.Application.Pos;

/// <summary>A sellable item as the POS shows it. <c>StockAvailable</c> is null for services and while Inventory is not installed.</summary>
public sealed record PosVariantDto(
    Guid Id,
    Guid ProductId,
    string Sku,
    string DisplayName,
    [property: MoneyString] decimal Price,
    Guid? TaxProfileId,
    SellBy SellBy,
    string Uom,
    bool TrackStock,
    bool AllowNegativeStock,
    bool NoDiscount,
    Guid? CategoryId,
    Guid? ImageAssetId,
    string? ImageUrl,
    [property: QuantityString] decimal? StockAvailable);

public sealed record PosLookupDto(
    PosVariantDto Variant,
    CodeMatch MatchedBy,
    [property: QuantityString] decimal? EmbeddedQuantity,
    [property: MoneyString] decimal? EmbeddedPrice);

public sealed record SnapshotPosition(DateTimeOffset At, Guid Id);

public sealed record CatalogSnapshotDto(IReadOnlyList<PosVariantDto> Changed, IReadOnlyList<Guid> Deleted, string? NextCursor, bool HasMore);

public interface IPosQueries
{
    Task<PosVariantDto?> GetPosVariantAsync(Guid variantId, CancellationToken cancellationToken);

    Task<IReadOnlyList<PosVariantDto>> SearchAsync(string query, int limit, Guid? categoryId, CancellationToken cancellationToken);

    Task<(IReadOnlyList<PosVariantDto> Changed, IReadOnlyList<Guid> Deleted, SnapshotPosition? Last, bool HasMore)> SnapshotAsync(SnapshotPosition? since, int limit, CancellationToken cancellationToken);
}

public sealed record PosLookupQuery(string Code) : IQuery<PosLookupDto>;

public sealed record PosSearchQuery(string Query, int? Limit, Guid? CategoryId) : IQuery<IReadOnlyList<PosVariantDto>>;

public sealed record CatalogSnapshotQuery(string? Since, int? Limit) : IQuery<CatalogSnapshotDto>;

internal sealed class PosHandlers(IPosQueries queries, ICatalogReader reader, IStockAvailabilityQuery stock, ICurrentActor actor) :
    IQueryHandler<PosLookupQuery, PosLookupDto>,
    IQueryHandler<PosSearchQuery, IReadOnlyList<PosVariantDto>>,
    IQueryHandler<CatalogSnapshotQuery, CatalogSnapshotDto>
{
    public const int SearchDefaultLimit = 20;
    public const int SearchMaxLimit = 50;
    public const int SnapshotDefaultLimit = 500;
    public const int SnapshotMaxLimit = 2000;

    public async Task<Result<PosLookupDto>> Handle(PosLookupQuery query, CancellationToken cancellationToken)
    {
        var code = query.Code?.Trim();
        if (string.IsNullOrEmpty(code))
        {
            return Error.Validation("code", "is required");
        }

        var outcome = await reader.FindByCodeAsync(code, cancellationToken);
        if (outcome.CodeAmbiguous)
        {
            return Error.From(ErrorCodes.CodeAmbiguous, detail: $"The code {code} is a barcode of one item and the SKU of another");
        }

        if (outcome.Match is not { } match)
        {
            return Error.From(ErrorCodes.CodeNotFound, detail: $"No active item matches {code}");
        }

        var variant = await queries.GetPosVariantAsync(match.Variant.VariantId, cancellationToken);
        if (variant is null)
        {
            return Error.From(ErrorCodes.CodeNotFound, detail: $"No active item matches {code}");
        }

        variant = (await WithStock([variant], cancellationToken))[0];
        return new PosLookupDto(variant, match.MatchedBy, match.EmbeddedQuantity, match.EmbeddedPrice);
    }

    public async Task<Result<IReadOnlyList<PosVariantDto>>> Handle(PosSearchQuery query, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query.Query))
        {
            return Result<IReadOnlyList<PosVariantDto>>.Success([]);
        }

        var limit = query.Limit is null or < 1 ? SearchDefaultLimit : Math.Min(query.Limit.Value, SearchMaxLimit);
        var found = await queries.SearchAsync(query.Query.Trim(), limit, query.CategoryId, cancellationToken);
        return Result<IReadOnlyList<PosVariantDto>>.Success(await WithStock(found, cancellationToken));
    }

    public async Task<Result<CatalogSnapshotDto>> Handle(CatalogSnapshotQuery query, CancellationToken cancellationToken)
    {
        SnapshotPosition? since = null;
        if (!string.IsNullOrWhiteSpace(query.Since) && !CursorCodec.TryDecode(query.Since, out since))
        {
            return Error.Validation("since", "is not a valid cursor", "invalid_cursor");
        }

        var limit = query.Limit is null or < 1 ? SnapshotDefaultLimit : Math.Min(query.Limit.Value, SnapshotMaxLimit);
        var (changed, deleted, last, hasMore) = await queries.SnapshotAsync(since, limit, cancellationToken);
        var next = last is null ? query.Since : CursorCodec.Encode(last);
        return new CatalogSnapshotDto(await WithStock(changed, cancellationToken), deleted, next, hasMore);
    }

    private async Task<IReadOnlyList<PosVariantDto>> WithStock(IReadOnlyList<PosVariantDto> items, CancellationToken cancellationToken)
    {
        if (actor.BranchId is not { } branch || items.Count == 0)
        {
            return items;
        }

        var tracked = items.Where(i => i.TrackStock).Select(i => i.Id).ToList();
        if (tracked.Count == 0)
        {
            return items;
        }

        var available = await stock.GetAvailableAsync(branch, tracked, cancellationToken);
        return [.. items.Select(i => available.TryGetValue(i.Id, out var quantity) ? i with { StockAvailable = quantity } : i)];
    }
}
