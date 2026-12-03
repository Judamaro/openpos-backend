// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Infrastructure.Endpoints;

/// <summary>Body of <c>POST /categories</c>.</summary>
/// <param name="Id">Optional client-generated identifier (idempotent creation).</param>
/// <param name="Name">Category name.</param>
/// <param name="ParentId">Parent category, or <c>null</c> for a root category.</param>
/// <param name="CodePrefix">Prefix used when generating SKUs of the products of this category.</param>
/// <param name="TaxProfileId">Tax profile inherited by the products of this category.</param>
/// <param name="SortOrder">Position among its siblings.</param>
/// <param name="Color">Display color of the category in the POS.</param>
public sealed record CreateCategoryRequest(Guid? Id, string Name, Guid? ParentId, string? CodePrefix, Guid? TaxProfileId, int? SortOrder, string? Color);

/// <summary>PATCH body of a category: absent leaves a field unchanged; an explicit null clears <c>parent_id</c>, <c>tax_profile_id</c> or <c>color</c>.</summary>
/// <param name="Name">New name.</param>
/// <param name="ParentId">New parent category.</param>
/// <param name="CodePrefix">New SKU prefix.</param>
/// <param name="TaxProfileId">New default tax profile.</param>
/// <param name="SortOrder">New position among its siblings.</param>
/// <param name="Color">New display color.</param>
/// <param name="Status">New status (active or archived).</param>
public sealed record UpdateCategoryRequest(
    string? Name,
    Patchable<Guid?> ParentId,
    string? CodePrefix,
    Patchable<Guid?> TaxProfileId,
    int? SortOrder,
    Patchable<string?> Color,
    ItemStatus? Status);

/// <summary>Variant of a product being created.</summary>
/// <param name="Id">Optional client-generated identifier.</param>
/// <param name="Sku">SKU; generated from the category prefix when omitted.</param>
/// <param name="NameSuffix">Text appended to the product name to tell variants apart.</param>
/// <param name="Price">Selling price.</param>
/// <param name="Cost">Unit cost.</param>
/// <param name="LowStockThreshold">Quantity at or below which the low-stock alert fires.</param>
/// <param name="Barcodes">Barcodes of the variant.</param>
public sealed record CreateVariantRequest(
    Guid? Id,
    string? Sku,
    string? NameSuffix,
    [property: MoneyString] decimal Price,
    [property: MoneyString] decimal? Cost,
    [property: QuantityString] decimal? LowStockThreshold,
    IReadOnlyList<BarcodeInput>? Barcodes);

/// <summary>Body of <c>POST /products</c>: the product and its first variant.</summary>
/// <param name="Id">Optional client-generated identifier.</param>
/// <param name="CategoryId">Category of the product.</param>
/// <param name="Name">Product name.</param>
/// <param name="Description">Free-text description.</param>
/// <param name="Brand">Brand.</param>
/// <param name="TaxProfileId">Tax profile; falls back to the category and the default profile.</param>
/// <param name="TrackStock">Whether stock is tracked.</param>
/// <param name="SellBy">How the product is sold (unit, weight...).</param>
/// <param name="Uom">Unit of measure.</param>
/// <param name="AllowZeroPrice">Whether it may be sold at price zero.</param>
/// <param name="AllowNegativeStock">Whether it may be sold without stock.</param>
/// <param name="NoDiscount">Whether discounts are forbidden on it.</param>
/// <param name="ImageAssetId">Image asset of the product.</param>
/// <param name="Variant">First variant.</param>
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
/// <param name="Sku">New SKU.</param>
/// <param name="NameSuffix">New name suffix.</param>
/// <param name="LowStockThreshold">New low-stock threshold.</param>
/// <param name="Barcodes">Replacement list of barcodes.</param>
/// <param name="Price">Never accepted: prices change through <c>PUT /variants/{id}/price</c> (a body carrying it is rejected).</param>
/// <param name="Cost">Never accepted: costs change through <c>PUT /variants/{id}/price</c> (a body carrying it is rejected).</param>
public sealed record UpdateVariantRequest(
    string? Sku,
    Patchable<string?> NameSuffix,
    Patchable<decimal?> LowStockThreshold,
    IReadOnlyList<BarcodeInput>? Barcodes,
    JsonElement? Price = null,
    JsonElement? Cost = null);

/// <summary>PATCH body: absent leaves a field unchanged; an explicit null clears description, brand, category_id, tax_profile_id or image_asset_id.</summary>
/// <param name="Name">New name.</param>
/// <param name="Description">New description.</param>
/// <param name="Brand">New brand.</param>
/// <param name="CategoryId">New category.</param>
/// <param name="TaxProfileId">New tax profile.</param>
/// <param name="TrackStock">New stock-tracking flag.</param>
/// <param name="SellBy">New sell-by mode.</param>
/// <param name="Uom">New unit of measure.</param>
/// <param name="AllowZeroPrice">New zero-price flag.</param>
/// <param name="AllowNegativeStock">New negative-stock flag.</param>
/// <param name="NoDiscount">New no-discount flag.</param>
/// <param name="ImageAssetId">New image asset.</param>
/// <param name="Variant">Variant fields to change.</param>
/// <param name="Price">Never accepted: prices change through <c>PUT /variants/{id}/price</c> (a body carrying it is rejected).</param>
/// <param name="Cost">Never accepted: costs change through <c>PUT /variants/{id}/price</c> (a body carrying it is rejected).</param>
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
    UpdateVariantRequest? Variant,
    JsonElement? Price = null,
    JsonElement? Cost = null)
{
    /// <summary>Rejects a body that tries to change the price or the cost through the product PATCH.</summary>
    /// <returns>A VALIDATION_FAILED error naming the offending fields and <c>PUT /variants/{id}/price</c>, or null when the body is fine.</returns>
    public Error? RejectPriceFields()
    {
        var fields = new List<FieldError>();
        AddField(fields, "price", Price);
        AddField(fields, "cost", Cost);
        AddField(fields, "variant.price", Variant?.Price);
        AddField(fields, "variant.cost", Variant?.Cost);
        return fields.Count == 0 ? null : Error.Validation(fields, "Prices and costs are not changed through PATCH /products/{id}: use PUT /variants/{id}/price");
    }

    private static void AddField(List<FieldError> fields, string field, JsonElement? value)
    {
        if (value is { ValueKind: not JsonValueKind.Null and not JsonValueKind.Undefined })
        {
            fields.Add(new FieldError(field, "not_patchable", "Use PUT /variants/{id}/price to change prices and costs"));
        }
    }
}

/// <summary>Body of <c>PUT /variants/{id}/price</c>.</summary>
/// <param name="Price">New selling price.</param>
/// <param name="Cost">New unit cost, when it changes too.</param>
/// <param name="Reason">Why the price changed (kept in the price history).</param>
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
                .ToCreatedResult(value => $"/api/v1/categories/{value.Id}"))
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
                    [FromQuery(Name = "sort")] string? sort,
                    IDispatcher dispatcher,
                    CancellationToken ct) =>
                ParseStatus(status) is { IsFailure: true } bad
                    ? bad.Error.ToProblem()
                    : (await dispatcher.Query(new ListProductsQuery(new ProductListFilter(q, ParseStatus(status).Value, category, limit ?? 0, cursor, sort)), ct)).ToHttpResult())
            .WithSummary("Lists products (cursor pagination; q searches name, brand and SKU; filter[status]=active|archived; filter[category] includes subcategories; sort, see the parameter)")
            .WithSort(ProductQueries.Sort.Description)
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
                    ct)).ToCreatedResult(value => $"/api/v1/products/{value.Id}"))
            .WithSummary("Creates a product with its default variant (SKU generated from the category prefix when omitted)")
            .RequirePermission(PermissionCodes.CatalogProductsCreate);

        products.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetProductQuery(id), ct)).ToHttpResult())
            .WithSummary("A product with its variant (ETag carries the product version)")
            .RequirePermission(PermissionCodes.CatalogRead);

        products.MapPatch("/{id:guid}", async (Guid id, UpdateProductRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                body.RejectPriceFields() is { } rejected
                ? rejected.ToProblem()
                : (await dispatcher.Send(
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
