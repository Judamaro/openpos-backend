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

/// <summary>A value of an option in <c>PUT /products/{id}/options</c>.</summary>
/// <param name="Id">Id of an existing value to rename or reorder; omit for a new value (an existing value with the same text is reused).</param>
/// <param name="Value">Text of the value, 1 to 30 characters.</param>
public sealed record OptionValueRequest(Guid? Id, string? Value);

/// <summary>An option axis in <c>PUT /products/{id}/options</c>; its position in the list is its position and the order of its values is their order.</summary>
/// <param name="Id">Id of the existing axis; omit for a new one.</param>
/// <param name="Name">Name of the axis, 1 to 30 characters.</param>
/// <param name="Values">Values of the axis, 1 to 50.</param>
public sealed record OptionRequest(Guid? Id, string? Name, IReadOnlyList<OptionValueRequest>? Values);

/// <summary>Body of <c>PUT /products/{id}/options</c>: the complete definition (an empty list removes the options of a product with a single variant).</summary>
/// <param name="Options">The axes, at most 3.</param>
public sealed record SetOptionsRequest(IReadOnlyList<OptionRequest>? Options);

/// <summary>Body of <c>POST /products/{id}/variants</c>.</summary>
/// <param name="Sku">SKU; generated from the category prefix when omitted.</param>
/// <param name="Price">Selling price.</param>
/// <param name="Cost">Unit cost; 0 when omitted.</param>
/// <param name="LowStockThreshold">Low-stock alert threshold.</param>
/// <param name="Barcodes">Barcodes of the variant.</param>
/// <param name="OptionValues">Value of every axis by axis name, for example <c>{"Talla":"M","Color":"Rojo"}</c>.</param>
public sealed record CreateProductVariantRequest(
    string? Sku,
    [property: MoneyString] decimal Price,
    [property: MoneyString] decimal? Cost,
    [property: QuantityString] decimal? LowStockThreshold,
    IReadOnlyList<BarcodeInput>? Barcodes,
    Dictionary<string, string>? OptionValues);

/// <summary>Body of <c>POST /products/{id}/variants/generate</c>.</summary>
/// <param name="Price">Selling price of the variants created.</param>
/// <param name="Cost">Cost of the variants created; 0 when omitted.</param>
public sealed record GenerateVariantsRequest([property: MoneyString] decimal Price, [property: MoneyString] decimal? Cost);

/// <summary>PATCH body of a variant: absent leaves a field unchanged. Prices go through <c>PUT /variants/{id}/price</c>; the suffix is derived from the option values.</summary>
/// <param name="Sku">New SKU.</param>
/// <param name="LowStockThreshold">New low-stock threshold (null clears it).</param>
/// <param name="Barcodes">Replacement list of barcodes.</param>
/// <param name="OptionValues">New value of every axis by axis name (re-combination).</param>
/// <param name="Price">Never accepted: prices change through <c>PUT /variants/{id}/price</c>.</param>
/// <param name="Cost">Never accepted: costs change through <c>PUT /variants/{id}/price</c>.</param>
/// <param name="NameSuffix">Never accepted: derived from the option values.</param>
public sealed record PatchVariantRequest(
    string? Sku,
    Patchable<decimal?> LowStockThreshold,
    IReadOnlyList<BarcodeInput>? Barcodes,
    Dictionary<string, string>? OptionValues,
    JsonElement? Price = null,
    JsonElement? Cost = null,
    JsonElement? NameSuffix = null)
{
    /// <summary>Rejects a body that carries a price, a cost or a name suffix.</summary>
    /// <returns>A VALIDATION_FAILED error naming the offending fields, or null when the body is fine.</returns>
    public Error? RejectFixedFields()
    {
        var fields = new List<FieldError>();
        Add(fields, "price", Price, "Use PUT /variants/{id}/price to change prices and costs");
        Add(fields, "cost", Cost, "Use PUT /variants/{id}/price to change prices and costs");
        Add(fields, "name_suffix", NameSuffix, "The suffix is derived from the option values (option_values)");
        return fields.Count == 0 ? null : Error.Validation(fields, "Prices, costs and the name suffix are not changed through PATCH /variants/{id}");
    }

    private static void Add(List<FieldError> fields, string field, JsonElement? value, string message)
    {
        if (value is { ValueKind: not JsonValueKind.Null and not JsonValueKind.Undefined })
        {
            fields.Add(new FieldError(field, "not_patchable", message));
        }
    }
}

/// <summary>An option of a modifier group in the create and patch bodies.</summary>
/// <param name="Id">Id of an existing option to update (PATCH); omit for a new one.</param>
/// <param name="Name">Name, 1 to 60 characters.</param>
/// <param name="PriceDelta">Amount added to the price, 0 or more; read like the price (according to <c>prices_include_tax</c>).</param>
/// <param name="ConsumesVariantId">Variant whose stock the option consumes; goes with <c>consumes_quantity</c>.</param>
/// <param name="ConsumesQuantity">Quantity consumed per unit of the parent line, greater than 0 with at most 3 decimals.</param>
/// <param name="SortOrder">Position among the options; the position in the list when omitted.</param>
public sealed record ModifierOptionRequest(
    Guid? Id,
    string? Name,
    [property: MoneyString] decimal? PriceDelta,
    Guid? ConsumesVariantId,
    [property: QuantityString] decimal? ConsumesQuantity,
    int? SortOrder)
{
    internal ModifierOptionInput ToInput() => new(Id, Name ?? string.Empty, PriceDelta ?? 0m, ConsumesVariantId, ConsumesQuantity, SortOrder);
}

/// <summary>Body of <c>POST /modifier-groups</c>.</summary>
/// <param name="Id">Optional client-generated identifier.</param>
/// <param name="Name">Name of the group, 1 to 60 characters.</param>
/// <param name="MinSelect">Least options the cashier must pick, 0 or more.</param>
/// <param name="MaxSelect">Most options the cashier may pick, 1 or more and not less than <c>min_select</c>.</param>
/// <param name="Options">The options, 1 to 30.</param>
public sealed record CreateModifierGroupRequest(Guid? Id, string? Name, int? MinSelect, int? MaxSelect, IReadOnlyList<ModifierOptionRequest>? Options);

/// <summary>PATCH body of a modifier group: absent leaves a field unchanged; when <c>options</c> is present it replaces the options (those with an id are updated, new ones are created, absent ones are archived).</summary>
/// <param name="Name">New name.</param>
/// <param name="MinSelect">New minimum.</param>
/// <param name="MaxSelect">New maximum.</param>
/// <param name="Options">The complete options.</param>
public sealed record UpdateModifierGroupRequest(string? Name, int? MinSelect, int? MaxSelect, IReadOnlyList<ModifierOptionRequest>? Options);

/// <summary>Body of <c>PUT /products/{id}/modifier-groups</c>.</summary>
/// <param name="GroupIds">The active groups in presentation order, at most 10.</param>
public sealed record SetModifierGroupsRequest(IReadOnlyList<Guid>? GroupIds);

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

        products.MapPut("/{id:guid}/options", async (Guid id, SetOptionsRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new SetProductOptionsCommand(
                        id,
                        version.Value,
                        [.. (body.Options ?? []).Select(option => new OptionInput(option.Id, option.Name ?? string.Empty, [.. (option.Values ?? []).Select(value => new OptionValueInput(value.Id, value.Value ?? string.Empty))]))]),
                    ct)).ToHttpResult())
            .WithSummary("Replaces the option axes (0 to 3, each with 1 to 50 values) and returns the product; requires the product's If-Match. Once defined, axes cannot be added, removed or reordered (OPTIONS_LOCKED) and a value used by a variant cannot be removed (OPTION_VALUE_IN_USE)")
            .RequirePermission(PermissionCodes.CatalogProductsUpdate)
            .WithIfMatch();

        products.MapPost("/{id:guid}/variants", async (Guid id, CreateProductVariantRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new CreateVariantCommand(id, body.Sku, body.Price, body.Cost, body.LowStockThreshold, body.Barcodes, body.OptionValues), ct))
                .ToCreatedResult(_ => $"/api/v1/products/{id}"))
            .WithSummary("Adds a variant with a value for every option axis (VARIANT_COMBINATION_TAKEN, PRODUCT_HAS_NO_OPTIONS, VARIANT_LIMIT_EXCEEDED at 100); SKU generated when omitted; bumps the product version")
            .RequirePermission(PermissionCodes.CatalogProductsCreate);

        products.MapPost("/{id:guid}/variants/generate", async (Guid id, GenerateVariantsRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new GenerateVariantsCommand(id, body.Price, body.Cost ?? 0m), ct)).ToHttpResult())
            .WithSummary("Creates the combinations of option values that have no variant yet with the given price and cost and returns the product (VARIANT_LIMIT_EXCEEDED at 100)")
            .RequirePermission(PermissionCodes.CatalogProductsCreate);

        products.MapDelete("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new DeleteProductCommand(id), ct)).ToHttpResult())
            .WithSummary("Soft-deletes a product (its SKU and barcodes become reusable)")
            .RequirePermission(PermissionCodes.CatalogProductsUpdate);

        products.MapPut("/{id:guid}/modifier-groups", async (Guid id, SetModifierGroupsRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new SetProductModifierGroupsCommand(id, version.Value, body.GroupIds ?? []), ct)).ToHttpResult())
            .WithSummary("Replaces the modifier groups of a product and returns the product; requires the product's If-Match, checked before anything else (ordered, at most 10, only active groups: MODIFIER_GROUP_INACTIVE; MODIFIER_CONSUMPTION_INVALID when one of its variants is consumed by a modifier option)")
            .RequirePermission(PermissionCodes.CatalogProductsUpdate)
            .WithIfMatch();

        var modifierGroups = endpoints.MapGroup("/modifier-groups").WithTags("Modifiers");

        modifierGroups.MapGet("/", async ([FromQuery(Name = "filter[status]")] string? status, IDispatcher dispatcher, CancellationToken ct) =>
                ParseStatus(status) is { IsFailure: true } bad
                    ? bad.Error.ToProblem()
                    : (await dispatcher.Query(new ListModifierGroupsQuery(ParseStatus(status).Value), ct)).ToHttpResult(list => Results.Ok(new { data = list, next_cursor = (string?)null })))
            .WithSummary("Lists the modifier groups with their options (filter[status]=active|archived)")
            .RequirePermission(PermissionCodes.CatalogRead);

        modifierGroups.MapPost("/", async (CreateModifierGroupRequest body, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new CreateModifierGroupCommand(body.Id, body.Name ?? string.Empty, body.MinSelect ?? 0, body.MaxSelect ?? 1, [.. (body.Options ?? []).Select(option => option.ToInput())]),
                    ct)).ToCreatedResult(value => $"/api/v1/modifier-groups/{value.Id}"))
            .WithSummary("Creates a modifier group with 1 to 30 options (price_delta, optional consumption of an ingredient variant: MODIFIER_CONSUMPTION_INVALID)")
            .RequirePermission(PermissionCodes.CatalogProductsUpdate);

        modifierGroups.MapGet("/{id:guid}", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Query(new GetModifierGroupQuery(id), ct)).ToHttpResult())
            .WithSummary("A modifier group with its options, archived ones included (ETag carries the version)")
            .RequirePermission(PermissionCodes.CatalogRead);

        modifierGroups.MapPatch("/{id:guid}", async (Guid id, UpdateModifierGroupRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(
                    new UpdateModifierGroupCommand(id, version.Value, body.Name, body.MinSelect, body.MaxSelect, body.Options is null ? null : [.. body.Options.Select(option => option.ToInput())]),
                    ct)).ToHttpResult())
            .WithSummary("Updates a modifier group; options replace the current ones (with id: update, new: create, absent: archive); requires If-Match")
            .RequirePermission(PermissionCodes.CatalogProductsUpdate)
            .WithIfMatch();

        modifierGroups.MapPost("/{id:guid}/archive", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ArchiveModifierGroupCommand(id), ct)).ToHttpResult())
            .WithSummary("Archives a modifier group: it disappears from the products and the POS; existing sales keep their snapshots")
            .RequirePermission(PermissionCodes.CatalogProductsUpdate);

        modifierGroups.MapPost("/{id:guid}/restore", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new RestoreModifierGroupCommand(id), ct)).ToHttpResult())
            .WithSummary("Restores an archived modifier group")
            .RequirePermission(PermissionCodes.CatalogProductsUpdate);

        var variants = endpoints.MapGroup("/variants").WithTags("Products");

        variants.MapPut("/{id:guid}/price", async (Guid id, ChangePriceRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ChangeVariantPriceCommand(id, version.Value, body.Price, body.Cost, body.Reason), ct)).ToHttpResult())
            .WithSummary("Changes the price and optionally the cost (sensitive, audited, appends price_history); requires the variant's If-Match")
            .RequirePermission(PermissionCodes.CatalogPricesUpdate)
            .WithIfMatch();

        variants.MapPatch("/{id:guid}", async (Guid id, PatchVariantRequest body, ExpectedVersion version, IDispatcher dispatcher, CancellationToken ct) =>
                body.RejectFixedFields() is { } rejected
                ? rejected.ToProblem()
                : (await dispatcher.Send(new UpdateVariantCommand(id, version.Value, body.Sku, body.LowStockThreshold, body.Barcodes, body.OptionValues), ct)).ToHttpResult())
            .WithSummary("Updates a variant's SKU, threshold, barcodes and option values (re-combination, VARIANT_COMBINATION_TAKEN); requires the variant's If-Match")
            .RequirePermission(PermissionCodes.CatalogProductsUpdate)
            .WithIfMatch();

        variants.MapPost("/{id:guid}/archive", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new ArchiveVariantCommand(id), ct)).ToHttpResult())
            .WithSummary("Archives a variant: it leaves the POS search and cannot be sold (VARIANT_IS_DEFAULT, LAST_ACTIVE_VARIANT)")
            .RequirePermission(PermissionCodes.CatalogProductsUpdate);

        variants.MapPost("/{id:guid}/restore", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new RestoreVariantCommand(id), ct)).ToHttpResult())
            .WithSummary("Restores an archived variant")
            .RequirePermission(PermissionCodes.CatalogProductsUpdate);

        variants.MapPost("/{id:guid}/make-default", async (Guid id, IDispatcher dispatcher, CancellationToken ct) =>
                (await dispatcher.Send(new MakeVariantDefaultCommand(id), ct)).ToHttpResult())
            .WithSummary("Makes an active variant the default one of its product (the previous default stops being it)")
            .RequirePermission(PermissionCodes.CatalogProductsUpdate);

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
