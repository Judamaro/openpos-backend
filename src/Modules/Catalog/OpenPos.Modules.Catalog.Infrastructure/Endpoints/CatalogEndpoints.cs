// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.AspNetCore.Mvc;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Modules.Catalog.Application.Categories;
using OpenPos.Modules.Catalog.Application.Products;
using OpenPos.Modules.Catalog.Domain;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Json;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.ValueObjects;
using OpenPos.Web.Http;
using OpenPos.Web.Security;

namespace OpenPos.Modules.Catalog.Infrastructure.Endpoints;

public sealed record CreateCategoryRequest(Guid? Id, string Name, Guid? ParentId, string? CodePrefix, Guid? TaxProfileId, int? SortOrder, string? Color);

public sealed record UpdateCategoryRequest(
    string? Name,
    Patchable<Guid?> ParentId,
    string? CodePrefix,
    Patchable<Guid?> TaxProfileId,
    int? SortOrder,
    Patchable<string?> Color,
    ItemStatus? Status);

public sealed record CreateVariantRequest(
    Guid? Id,
    string? Sku,
    string? NameSuffix,
    [property: MoneyString] decimal Price,
    [property: MoneyString] decimal? Cost,
    [property: QuantityString] decimal? LowStockThreshold,
    IReadOnlyList<BarcodeInput>? Barcodes);

public sealed record CreateProductRequest(
    Guid? Id,
    Guid? CategoryId,
    string Name,
    string? Description,
    string? Brand,
    Guid? TaxProfileId,
    bool? TrackStock,
    SellBy? SellBy,
    string? Uom,
    bool? AllowZeroPrice,
    bool? AllowNegativeStock,
    bool? NoDiscount,
    Guid? ImageAssetId,
    CreateVariantRequest Variant);

/// <summary>Variant fields editable through the product PATCH. Prices go through <c>PUT /variants/{id}/price</c>. The threshold is a JSON number.</summary>
public sealed record UpdateVariantRequest(string? Sku, Patchable<string?> NameSuffix, Patchable<decimal?> LowStockThreshold, IReadOnlyList<BarcodeInput>? Barcodes);

/// <summary>PATCH body: absent leaves a field unchanged; an explicit null clears description, brand, category_id, tax_profile_id or image_asset_id.</summary>
public sealed record UpdateProductRequest(
    string? Name,
    Patchable<string?> Description,
    Patchable<string?> Brand,
    Patchable<Guid?> CategoryId,
    Patchable<Guid?> TaxProfileId,
    bool? TrackStock,
    SellBy? SellBy,
    string? Uom,
    bool? AllowZeroPrice,
    bool? AllowNegativeStock,
    bool? NoDiscount,
    Patchable<Guid?> ImageAssetId,
    UpdateVariantRequest? Variant);

public sealed record ChangePriceRequest([property: MoneyString] decimal Price, [property: MoneyString] decimal? Cost, string? Reason);

internal static class CatalogEndpoints
{
    public static void MapCatalogEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var categories = endpoints.MapGroup("/categories").WithTags("Categories");

        categories.MapGet("/", async (IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new ListCategoriesQuery(), ct)).ToHttpResult(list => Results.Ok(new { data = list, next_cursor = (string?)null })))
            .WithSummary("The category tree as a flat list with parent_id and depth")
            .RequirePermission(PermissionCodes.CatalogRead);

        categories.MapPost("/", async (CreateCategoryRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CreateCategoryCommand(body.Id, body.Name, body.ParentId, body.CodePrefix, body.TaxProfileId, body.SortOrder, body.Color), ct))
                .ToCreatedResult(c => $"/api/v1/categories/{c.Id}"))
            .WithSummary("Creates a category (up to 4 levels: CATEGORY_DEPTH_EXCEEDED)")
            .RequirePermission(PermissionCodes.CatalogCategoriesManage);

        categories.MapPatch("/{id:guid}", async (Guid id, UpdateCategoryRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new UpdateCategoryCommand(id, version.Value, new CategoryPatch(body.Name, body.ParentId, body.CodePrefix, body.TaxProfileId, body.SortOrder, body.Color, body.Status)),
                    ct)).ToHttpResult())
            .WithSummary("Updates or moves a category; requires If-Match")
            .RequirePermission(PermissionCodes.CatalogCategoriesManage)
            .WithIfMatch();

        categories.MapDelete("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DeleteCategoryCommand(id), ct)).ToHttpResult())
            .WithSummary("Deletes a category without subcategories or active products (CATEGORY_NOT_EMPTY)")
            .RequirePermission(PermissionCodes.CatalogCategoriesManage);

        var products = endpoints.MapGroup("/products").WithTags("Products");

        products.MapGet("/", async (
                    [FromQuery(Name = "q")] string? q,
                    [FromQuery(Name = "filter[status]")] string? status,
                    [FromQuery(Name = "filter[category]")] Guid? category,
                    [FromQuery(Name = "limit")] int? limit,
                    [FromQuery(Name = "cursor")] string? cursor,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                ParseStatus(status) is { IsFailure: true } bad
                    ? bad.Error.ToProblem()
                    : (await dispatcher.Query(new ListProductsQuery(new ProductListFilter(q, ParseStatus(status).Value, category, limit ?? 0, cursor)), ct)).ToHttpResult())
            .WithSummary("Lists products (cursor pagination; q searches name, brand and SKU; filter[status]=active|archived; filter[category] includes subcategories)")
            .RequirePermission(PermissionCodes.CatalogRead);

        products.MapPost("/", async (CreateProductRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new CreateProductCommand(
                        body.Id,
                        body.CategoryId,
                        body.Name,
                        body.Description,
                        body.Brand,
                        body.TaxProfileId,
                        body.TrackStock,
                        body.SellBy,
                        body.Uom,
                        body.AllowZeroPrice,
                        body.AllowNegativeStock,
                        body.NoDiscount,
                        body.ImageAssetId,
                        new CreateVariantInput(body.Variant.Id, body.Variant.Sku, body.Variant.NameSuffix, body.Variant.Price, body.Variant.Cost, body.Variant.LowStockThreshold, body.Variant.Barcodes)),
                    ct)).ToCreatedResult(p => $"/api/v1/products/{p.Id}"))
            .WithSummary("Creates a product with its default variant (SKU generated from the category prefix when omitted)")
            .RequirePermission(PermissionCodes.CatalogProductsCreate);

        products.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetProductQuery(id), ct)).ToHttpResult())
            .WithSummary("A product with its variant (ETag carries the product version)")
            .RequirePermission(PermissionCodes.CatalogRead);

        products.MapPatch("/{id:guid}", async (Guid id, UpdateProductRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new UpdateProductCommand(
                        id,
                        version.Value,
                        new ProductPatch(
                            body.Name,
                            body.Description,
                            body.Brand,
                            body.CategoryId,
                            body.TaxProfileId,
                            body.TrackStock,
                            body.SellBy,
                            body.Uom,
                            body.AllowZeroPrice,
                            body.AllowNegativeStock,
                            body.NoDiscount,
                            body.ImageAssetId),
                        body.Variant is null ? null : new VariantPatch(body.Variant.Sku, body.Variant.NameSuffix, body.Variant.LowStockThreshold),
                        body.Variant?.Barcodes),
                    ct)).ToHttpResult())
            .WithSummary("Updates a product and its variant's SKU, suffix, threshold and barcodes; requires If-Match")
            .RequirePermission(PermissionCodes.CatalogProductsUpdate)
            .WithIfMatch();

        products.MapPost("/{id:guid}/archive", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ArchiveProductCommand(id), ct)).ToHttpResult())
            .WithSummary("Archives a product: it disappears from the POS but stays in reports")
            .RequirePermission(PermissionCodes.CatalogProductsUpdate);

        products.MapPost("/{id:guid}/restore", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new RestoreProductCommand(id), ct)).ToHttpResult())
            .WithSummary("Restores an archived product")
            .RequirePermission(PermissionCodes.CatalogProductsUpdate);

        products.MapDelete("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DeleteProductCommand(id), ct)).ToHttpResult())
            .WithSummary("Soft-deletes a product (its SKU and barcodes become reusable)")
            .RequirePermission(PermissionCodes.CatalogProductsUpdate);

        var variants = endpoints.MapGroup("/variants").WithTags("Products");

        variants.MapPut("/{id:guid}/price", async (Guid id, ChangePriceRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ChangeVariantPriceCommand(id, version.Value, body.Price, body.Cost, body.Reason), ct)).ToHttpResult())
            .WithSummary("Changes the price and optionally the cost (sensitive, audited, appends price_history); requires the variant's If-Match")
            .RequirePermission(PermissionCodes.CatalogPricesUpdate)
            .WithIfMatch();

        variants.MapGet("/{id:guid}/price-history", async (
                    Guid id,
                    [FromQuery(Name = "limit")] int? limit,
                    [FromQuery(Name = "cursor")] string? cursor,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                (await dispatcher.Query(new ListPriceHistoryQuery(id, limit, cursor), ct)).ToHttpResult())
            .WithSummary("Price and cost changes of a variant, newest first")
            .RequirePermission(PermissionCodes.CatalogRead);
    }

    internal static Result<ItemStatus?> ParseStatus(string? value) => value?.Trim().ToUpperInvariant() switch
    {
        null or "" => Result<ItemStatus?>.Success(null),
        "ACTIVE" => Result<ItemStatus?>.Success(ItemStatus.Active),
        "ARCHIVED" => Result<ItemStatus?>.Success(ItemStatus.Archived),
        _ => Error.Validation("filter[status]", "must be active or archived"),
    };
}
