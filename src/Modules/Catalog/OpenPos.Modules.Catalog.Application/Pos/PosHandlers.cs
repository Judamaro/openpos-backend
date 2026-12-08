// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Pos;

/// <summary>A sellable item as the POS shows it. <c>StockAvailable</c> is null for services and while Inventory is not installed.</summary>
/// <param name="Id">The variant.</param>
/// <param name="ProductId">The product.</param>
/// <param name="Sku">The SKU.</param>
/// <param name="DisplayName">The product name with the variant suffix.</param>
/// <param name="Price">The selling price.</param>
/// <param name="TaxProfileId">The tax profile assigned to the product, or null to inherit.</param>
/// <param name="SellBy">Whether the item is sold by unit or by weight.</param>
/// <param name="Uom">The unit of measure.</param>
/// <param name="TrackStock">Whether the stock is tracked.</param>
/// <param name="AllowNegativeStock">Whether the stock may go negative.</param>
/// <param name="NoDiscount">Whether discounts are blocked.</param>
/// <param name="CategoryId">The category, or null.</param>
/// <param name="ImageAssetId">The image asset, or null.</param>
/// <param name="ImageUrl">The URL of the image, or null.</param>
/// <param name="StockAvailable">The stock available at the branch of the caller, or null.</param>
/// <param name="OptionValues">The value of each option axis of the variant (empty for a product without options).</param>
/// <param name="ModifierGroups">The active modifier groups of the product with their active options, in presentation order (CAT-05).</param>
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
    [property: QuantityString] decimal? StockAvailable,
    IReadOnlyList<VariantOptionValueDto> OptionValues,
    IReadOnlyList<ModifierGroupDto> ModifierGroups);

/// <summary>The result of a code lookup at the POS.</summary>
/// <param name="Variant">The item found.</param>
/// <param name="MatchedBy">How the code was resolved.</param>
/// <param name="EmbeddedQuantity">The weight embedded in a scale barcode, or null.</param>
/// <param name="EmbeddedPrice">The price embedded in a scale barcode, or null.</param>
public sealed record PosLookupDto(
    PosVariantDto Variant,
    CodeMatch MatchedBy,
    [property: QuantityString] decimal? EmbeddedQuantity,
    [property: MoneyString] decimal? EmbeddedPrice);

/// <summary>Position of an incremental catalog snapshot.</summary>
/// <param name="At">The update instant of the last item sent.</param>
/// <param name="Id">The id of the last item sent.</param>
public sealed record SnapshotPosition(DateTimeOffset At, Guid Id);

/// <summary>A page of the incremental catalog snapshot the POS syncs from.</summary>
/// <param name="Changed">The items created or changed since the cursor.</param>
/// <param name="Deleted">The items removed since the cursor.</param>
/// <param name="NextCursor">The cursor of the next page.</param>
/// <param name="HasMore">Whether more pages follow.</param>
/// <param name="CatalogVersion">The cursor of the last change included in this response (the one the request sent when nothing changed): the version of the catalog the terminal holds after applying it (OFF-01 RN-5).</param>
public sealed record CatalogSnapshotDto(IReadOnlyList<PosVariantDto> Changed, IReadOnlyList<Guid> Deleted, string? NextCursor, bool HasMore, string? CatalogVersion);

/// <summary>Dapper read side of the POS.</summary>
public interface IPosQueries
{
    /// <summary>Gets an item as the POS shows it.</summary>
    /// <param name="variantId">The variant id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The item, or null when it does not exist or is not sellable.</returns>
    Task<PosVariantDto?> GetPosVariantAsync(Guid variantId, CancellationToken cancellationToken);

    /// <summary>Searches sellable items by text.</summary>
    /// <param name="query">The text.</param>
    /// <param name="limit">The maximum number of items.</param>
    /// <param name="categoryId">The category to keep, or null.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The items found.</returns>
    Task<IReadOnlyList<PosVariantDto>> SearchAsync(string query, int limit, Guid? categoryId, CancellationToken cancellationToken);

    /// <summary>Reads a page of the incremental snapshot.</summary>
    /// <param name="since">The position after which to read, or null for the beginning.</param>
    /// <param name="limit">The maximum number of items.</param>
    /// <param name="changedUpTo">When not null, only the items last changed at or before this instant (the watermark of the offline pull); the online endpoint sends null.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The changed items, the deleted ids, the position of the last item and whether more follow.</returns>
    Task<(IReadOnlyList<PosVariantDto> Changed, IReadOnlyList<Guid> Deleted, SnapshotPosition? Last, bool HasMore)> SnapshotAsync(SnapshotPosition? since, int limit, DateTimeOffset? changedUpTo, CancellationToken cancellationToken);

    /// <summary>The position of the most recent change of the catalog, the one a full snapshot ends at.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The position, or null when the catalog is empty.</returns>
    Task<SnapshotPosition?> LatestPositionAsync(CancellationToken cancellationToken);
}

/// <summary>Resolves a scanned or typed code (POS-04).</summary>
/// <param name="Code">The code.</param>
public sealed record PosLookupQuery(string Code) : IQuery<PosLookupDto>;

/// <summary>Searches items by text for the POS.</summary>
/// <param name="Query">The text.</param>
/// <param name="Limit">The maximum number of items, or null for the default.</param>
/// <param name="CategoryId">The category to keep, or null.</param>
public sealed record PosSearchQuery(string Query, int? Limit, Guid? CategoryId) : IQuery<IReadOnlyList<PosVariantDto>>;

/// <summary>Reads a page of the incremental catalog snapshot.</summary>
/// <param name="Since">The cursor returned by the previous page, or null.</param>
/// <param name="Limit">The maximum number of items, or null for the default.</param>
public sealed record CatalogSnapshotQuery(string? Since, int? Limit) : IQuery<CatalogSnapshotDto>;

/// <summary>Handles the POS queries: code lookup, search and incremental snapshot.</summary>
/// <param name="queries">The POS read side.</param>
/// <param name="reader">The catalog reader.</param>
/// <param name="stock">The stock availability query.</param>
/// <param name="actor">The current actor.</param>
internal sealed class PosHandlers(IPosQueries queries, ICatalogReader reader, IStockAvailabilityQuery stock, ICurrentActor actor) :
    IQueryHandler<PosLookupQuery, PosLookupDto>,
    IQueryHandler<PosSearchQuery, IReadOnlyList<PosVariantDto>>,
    IQueryHandler<CatalogSnapshotQuery, CatalogSnapshotDto>
{
    /// <summary>The default number of search results.</summary>
    public const int SearchDefaultLimit = 20;

    /// <summary>The largest number of search results.</summary>
    public const int SearchMaxLimit = 50;

    /// <summary>The default page size of the snapshot.</summary>
    public const int SnapshotDefaultLimit = 500;

    /// <summary>The largest page size of the snapshot.</summary>
    public const int SnapshotMaxLimit = 2000;

    /// <inheritdoc />
    public async Task<Result<PosLookupDto>> Handle(PosLookupQuery query, CancellationToken cancellationToken)
    {
        var code = query.Code?.Trim();
        if (string.IsNullOrEmpty(code))
        {
            return PosErrors.CodeRequired();
        }

        var outcome = await reader.FindByCodeAsync(code, cancellationToken);
        if (outcome.CodeAmbiguous)
        {
            return PosErrors.CodeAmbiguous(code);
        }

        if (outcome.Match is not { } match)
        {
            return PosErrors.CodeNotFound(code);
        }

        var variant = await queries.GetPosVariantAsync(match.Variant.VariantId, cancellationToken);
        if (variant is null)
        {
            return PosErrors.CodeNotFound(code);
        }

        variant = (await WithStock([variant], cancellationToken))[0];
        return new PosLookupDto(variant, match.MatchedBy, match.EmbeddedQuantity, match.EmbeddedPrice);
    }

    /// <inheritdoc />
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

    /// <inheritdoc />
    public async Task<Result<CatalogSnapshotDto>> Handle(CatalogSnapshotQuery query, CancellationToken cancellationToken)
    {
        SnapshotPosition? since = null;
        if (!string.IsNullOrWhiteSpace(query.Since) && !CursorCodec.TryDecode(query.Since, out since))
        {
            return PosErrors.InvalidCursor();
        }

        var limit = query.Limit is null or < 1 ? SnapshotDefaultLimit : Math.Min(query.Limit.Value, SnapshotMaxLimit);
        var (changed, deleted, last, hasMore) = await queries.SnapshotAsync(since, limit, null, cancellationToken);
        var next = last is null ? query.Since : CursorCodec.Encode(last);
        return new CatalogSnapshotDto(await WithStock(changed, cancellationToken), deleted, next, hasMore, next);
    }

    private async Task<IReadOnlyList<PosVariantDto>> WithStock(IReadOnlyList<PosVariantDto> items, CancellationToken cancellationToken)
    {
        if (actor.BranchId is not { } branch || items.Count == 0)
        {
            return items;
        }

        var tracked = items.Where(item => item.TrackStock).Select(item => item.Id).ToList();
        if (tracked.Count == 0)
        {
            return items;
        }

        var available = await stock.GetAvailableAsync(branch, tracked, cancellationToken);
        return [.. items.Select(item => available.TryGetValue(item.Id, out var quantity) ? item with { StockAvailable = quantity } : item)];
    }
}
