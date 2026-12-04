// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Products;

/// <summary>The variant data of a product creation.</summary>
/// <param name="Id">A client-supplied id, or null to generate one.</param>
/// <param name="Sku">The SKU; generated from the category prefix when blank.</param>
/// <param name="NameSuffix">The name suffix, or null.</param>
/// <param name="Price">The selling price.</param>
/// <param name="Cost">The cost; 0 when null.</param>
/// <param name="LowStockThreshold">The low-stock threshold, or null.</param>
/// <param name="Barcodes">The barcodes, or null for none.</param>
public sealed record CreateVariantInput([property: ClientGeneratedId] Guid? Id, [property: SensitiveDataExempt] string? Sku, string? NameSuffix, decimal Price, decimal? Cost, decimal? LowStockThreshold, IReadOnlyList<BarcodeInput>? Barcodes);

/// <summary>Creates a product with its default variant.</summary>
/// <param name="Id">A client-supplied id, or null to generate one.</param>
/// <param name="CategoryId">The category, or null.</param>
/// <param name="Name">The name.</param>
/// <param name="Description">The description.</param>
/// <param name="Brand">The brand.</param>
/// <param name="TaxProfileId">The tax profile, or null to inherit.</param>
/// <param name="TrackStock">Whether the stock is tracked; true when null.</param>
/// <param name="SellBy">Whether the product is sold by unit or by weight; unit when null.</param>
/// <param name="Uom">The unit of measure, or null for the default of the sell-by mode.</param>
/// <param name="AllowZeroPrice">Whether a zero price is allowed; false when null.</param>
/// <param name="AllowNegativeStock">Whether the stock may go negative; false when null.</param>
/// <param name="NoDiscount">Whether discounts are blocked; false when null.</param>
/// <param name="ImageAssetId">The image asset, or null.</param>
/// <param name="Variant">The default variant.</param>
public sealed record CreateProductCommand(
    [property: ClientGeneratedId] Guid? Id,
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
    CreateVariantInput Variant) : ICommand<ProductDto>;

/// <summary>Updates a product, its default variant and its barcodes.</summary>
/// <param name="Id">The product.</param>
/// <param name="ExpectedVersion">The version the client saw (<c>If-Match</c>).</param>
/// <param name="Patch">The product fields to change.</param>
/// <param name="Variant">The variant fields to change, or null.</param>
/// <param name="Barcodes">The complete barcode set, or null to keep the current one.</param>
public sealed record UpdateProductCommand(Guid Id, int ExpectedVersion, ProductPatch Patch, VariantPatch? Variant, IReadOnlyList<BarcodeInput>? Barcodes) : ICommand<ProductDto>;

/// <summary>Archives a product and its variant.</summary>
/// <param name="Id">The product.</param>
public sealed record ArchiveProductCommand(Guid Id) : ICommand<ProductDto>;

/// <summary>Restores an archived product and its variant.</summary>
/// <param name="Id">The product.</param>
public sealed record RestoreProductCommand(Guid Id) : ICommand<ProductDto>;

/// <summary>Soft-deletes a product and its variant.</summary>
/// <param name="Id">The product.</param>
public sealed record DeleteProductCommand(Guid Id) : ICommand;

/// <summary>Gets a product with its default variant.</summary>
/// <param name="Id">The product.</param>
public sealed record GetProductQuery(Guid Id) : IQuery<ProductDto>;

/// <summary>Lists products with cursor pagination.</summary>
/// <param name="Filter">The filter and the page request.</param>
public sealed record ListProductsQuery(ProductListFilter Filter) : IQuery<CursorPage<ProductDto>>;

/// <summary>PUT /variants/{id}/price: sensitive (★), audited with before and after, appends to price_history and publishes <c>price.changed</c>.</summary>
/// <param name="VariantId">The variant.</param>
/// <param name="ExpectedVersion">The version the client saw (<c>If-Match</c>).</param>
/// <param name="Price">The new selling price.</param>
/// <param name="Cost">The new cost, or null to keep the current one.</param>
/// <param name="Reason">The reason for the change, or null.</param>
[Audited(PermissionCodes.CatalogPricesUpdate)]
public sealed record ChangeVariantPriceCommand(Guid VariantId, int ExpectedVersion, decimal Price, decimal? Cost, string? Reason) : ICommand<VariantDto>;

/// <summary>Lists the price history of a variant.</summary>
/// <param name="VariantId">The variant.</param>
/// <param name="Limit">The page size, or null for the default.</param>
/// <param name="Cursor">The cursor of the page, or null for the first one.</param>
public sealed record ListPriceHistoryQuery(Guid VariantId, int? Limit, string? Cursor) : IQuery<CursorPage<PriceHistoryDto>>;

/// <summary>Shared validation of barcodes and references used by the create/update handlers and the importer.</summary>
internal static class ProductRules
{
    /// <summary>Parses and validates the barcodes sent by a client.</summary>
    /// <param name="inputs">The barcodes, or null for none.</param>
    /// <returns>The barcodes, or the validation error.</returns>
    public static Result<IReadOnlyList<Barcode>> ParseBarcodes(IReadOnlyList<BarcodeInput>? inputs)
    {
        var list = new List<Barcode>();
        foreach (var input in inputs ?? [])
        {
            BarcodeSymbology? symbology = null;
            if (!string.IsNullOrWhiteSpace(input.Symbology))
            {
                if (!BarcodeSymbologies.TryParse(input.Symbology, out var parsed))
                {
                    return ProductErrors.UnknownSymbology(input.Symbology);
                }

                symbology = parsed;
            }

            var barcode = Barcode.Create(input.Code, symbology);
            if (barcode.IsFailure)
            {
                return barcode.Error;
            }

            list.Add(barcode.Value);
        }

        return list;
    }

    /// <summary>BARCODE_TAKEN (with the SKU that owns the code in the detail) when another variant already has one of the codes.</summary>
    /// <param name="products">The product repository.</param>
    /// <param name="barcodes">The barcodes to check.</param>
    /// <param name="variantId">The variant that may own them, or null for a new variant.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or BARCODE_TAKEN.</returns>
    public static async Task<Result> EnsureBarcodesFree(IProductRepository products, IReadOnlyList<Barcode> barcodes, Guid? variantId, CancellationToken cancellationToken)
    {
        if (barcodes.Count == 0)
        {
            return Result.Success();
        }

        var owners = await products.FindBarcodeOwnersAsync([.. barcodes.Select(barcode => barcode.Value)], cancellationToken);
        var clash = owners.FirstOrDefault(owner => owner.VariantId != variantId);
        return clash is null
            ? Result.Success()
            : ProductErrors.BarcodeTaken(clash.Code, clash.Sku);
    }

    /// <summary>Generates the next free SKU of the prefix of the category (CAT-01 RN-1).</summary>
    /// <param name="categories">The category repository.</param>
    /// <param name="products">The product repository.</param>
    /// <param name="skuSequence">The SKU sequence.</param>
    /// <param name="categoryId">The category of the product, or null for the default prefix.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The SKU.</returns>
    public static async Task<string> GenerateSkuAsync(ICategoryRepository categories, IProductRepository products, ISkuSequence skuSequence, Guid? categoryId, CancellationToken cancellationToken)
    {
        var prefix = SkuFormat.DefaultPrefix;
        if (categoryId is { } id && await categories.GetAsync(id, cancellationToken) is { } category)
        {
            prefix = category.CodePrefix;
        }

        while (true)
        {
            var candidate = SkuFormat.Format(prefix, await skuSequence.NextAsync(prefix, cancellationToken));
            if (!await products.SkuExistsAsync(candidate, null, cancellationToken))
            {
                return candidate;
            }
        }
    }
}

/// <summary>Handles the product queries and commands (CAT-01).</summary>
/// <param name="products">The product repository.</param>
/// <param name="categories">The category repository.</param>
/// <param name="taxProfiles">The tax profile repository.</param>
/// <param name="skuSequence">The SKU sequence.</param>
/// <param name="queries">The product read side.</param>
/// <param name="unitOfWork">The unit of work.</param>
/// <param name="actor">The current actor.</param>
/// <param name="clock">The clock.</param>
/// <param name="audit">The audit log.</param>
/// <param name="events">The event bus.</param>
internal sealed class ProductHandlers(
    IProductRepository products,
    ICategoryRepository categories,
    ITaxProfileRepository taxProfiles,
    ISkuSequence skuSequence,
    IProductQueries queries,
    ICatalogUnitOfWork unitOfWork,
    ICurrentActor actor,
    IClock clock,
    IAuditLog audit,
    IEventBus events) :
    IQueryHandler<GetProductQuery, ProductDto>,
    IQueryHandler<ListProductsQuery, CursorPage<ProductDto>>,
    IQueryHandler<ListPriceHistoryQuery, CursorPage<PriceHistoryDto>>,
    ICommandHandler<CreateProductCommand, ProductDto>,
    ICommandHandler<UpdateProductCommand, ProductDto>,
    ICommandHandler<ArchiveProductCommand, ProductDto>,
    ICommandHandler<RestoreProductCommand, ProductDto>,
    ICommandHandler<DeleteProductCommand, Unit>,
    ICommandHandler<ChangeVariantPriceCommand, VariantDto>
{
    /// <inheritdoc />
    public async Task<Result<ProductDto>> Handle(GetProductQuery query, CancellationToken cancellationToken) =>
        await queries.GetAsync(query.Id, cancellationToken) is { } product ? product : ProductErrors.NotFound();

    /// <inheritdoc />
    public async Task<Result<CursorPage<ProductDto>>> Handle(ListProductsQuery query, CancellationToken cancellationToken) =>
        await queries.ListAsync(query.Filter with { Limit = PageLimits.Normalize(query.Filter.Limit) }, cancellationToken);

    /// <inheritdoc />
    public async Task<Result<CursorPage<PriceHistoryDto>>> Handle(ListPriceHistoryQuery query, CancellationToken cancellationToken)
    {
        if (await queries.GetVariantAsync(query.VariantId, cancellationToken) is null)
        {
            return ProductErrors.VariantNotFound();
        }

        return await queries.PriceHistoryAsync(query.VariantId, PageLimits.Normalize(query.Limit), query.Cursor, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<ProductDto>> Handle(CreateProductCommand command, CancellationToken cancellationToken)
    {
        var references = await CheckReferences(command.CategoryId, command.TaxProfileId, cancellationToken);
        if (references.IsFailure)
        {
            return references.Error;
        }

        var created = Product.Create(new ProductDraft(
            command.Id,
            command.CategoryId,
            command.Name,
            command.Description,
            command.Brand,
            command.TaxProfileId,
            command.TrackStock ?? true,
            command.SellBy ?? SellBy.Unit,
            command.Uom,
            command.AllowZeroPrice ?? false,
            command.AllowNegativeStock ?? false,
            command.NoDiscount ?? false,
            command.ImageAssetId));
        if (created.IsFailure)
        {
            return created.Error;
        }

        var product = created.Value;
        var input = command.Variant;

        // Cheap pre-checks give the friendly errors; the unique indexes stay the arbiter under concurrency.
        var sku = input.Sku;
        if (string.IsNullOrWhiteSpace(sku))
        {
            sku = await ProductRules.GenerateSkuAsync(categories, products, skuSequence, command.CategoryId, cancellationToken);
        }
        else if (await products.SkuExistsAsync(sku.Trim(), null, cancellationToken))
        {
            return ProductErrors.SkuTaken(sku.Trim());
        }

        var barcodes = ProductRules.ParseBarcodes(input.Barcodes);
        if (barcodes.IsFailure)
        {
            return barcodes.Error;
        }

        var free = await ProductRules.EnsureBarcodesFree(products, barcodes.Value, null, cancellationToken);
        if (free.IsFailure)
        {
            return free.Error;
        }

        var variant = ProductVariant.CreateDefault(product.Id, sku, input.Price, input.Cost ?? 0m, product.AllowZeroPrice, input.LowStockThreshold, input.NameSuffix, input.Id);
        if (variant.IsFailure)
        {
            return variant.Error;
        }

        var set = variant.Value.SetBarcodes(barcodes.Value);
        if (set.IsFailure)
        {
            return set.Error;
        }

        products.Add(product, variant.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var dto = (await queries.GetAsync(product.Id, cancellationToken))!;
        await audit.RecordAsync(new AuditEntry("catalog.product.created", "product", product.Id.ToString(), After: AuditView(dto)), cancellationToken);
        await events.PublishAsync(new ProductCreated(product.Id, variant.Value.Id, variant.Value.Sku, product.Name, product.CategoryId, "api"), cancellationToken: cancellationToken);
        return dto;
    }

    /// <inheritdoc />
    public async Task<Result<ProductDto>> Handle(UpdateProductCommand command, CancellationToken cancellationToken)
    {
        var product = await products.GetAsync(command.Id, cancellationToken);
        var variant = product is null ? null : await products.GetDefaultVariantAsync(product.Id, cancellationToken);
        if (product is null || variant is null)
        {
            return ProductErrors.NotFound();
        }

        var version = product.EnsureVersion(command.ExpectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        var before = await queries.GetAsync(product.Id, cancellationToken);
        var references = await CheckReferences(
            command.Patch.CategoryId.IsSet ? command.Patch.CategoryId.Value : null,
            command.Patch.TaxProfileId.IsSet ? command.Patch.TaxProfileId.Value : null,
            cancellationToken);
        if (references.IsFailure)
        {
            return references.Error;
        }

        var changed = new List<string>();
        var productChanges = product.Update(command.Patch);
        if (productChanges.IsFailure)
        {
            return productChanges.Error;
        }

        changed.AddRange(productChanges.Value);
        if (!product.AllowZeroPrice && variant.Price == 0)
        {
            return ProductErrors.VariantPriceIsZero();
        }

        if (command.Variant is { } patch)
        {
            if (patch.NameSuffix.IsSet && (await products.GetOptionsAsync(product.Id, cancellationToken)).Count > 0)
            {
                return ProductErrors.SuffixIsDerived();
            }

            if (patch.Sku is not null && !string.Equals(patch.Sku.Trim(), variant.Sku, StringComparison.OrdinalIgnoreCase)
                && await products.SkuExistsAsync(patch.Sku.Trim(), variant.Id, cancellationToken))
            {
                return ProductErrors.SkuTaken(patch.Sku.Trim());
            }

            var variantChanges = variant.Update(patch);
            if (variantChanges.IsFailure)
            {
                return variantChanges.Error;
            }

            changed.AddRange(variantChanges.Value);
        }

        if (command.Barcodes is not null)
        {
            var barcodes = ProductRules.ParseBarcodes(command.Barcodes);
            if (barcodes.IsFailure)
            {
                return barcodes.Error;
            }

            var free = await ProductRules.EnsureBarcodesFree(products, barcodes.Value, variant.Id, cancellationToken);
            if (free.IsFailure)
            {
                return free.Error;
            }

            var current = variant.Barcodes.Select(barcode => barcode.Code).Order().ToList();
            var set = variant.SetBarcodes(barcodes.Value);
            if (set.IsFailure)
            {
                return set.Error;
            }

            if (!current.SequenceEqual(variant.Barcodes.Select(barcode => barcode.Code).Order()))
            {
                changed.Add("barcodes");
            }
        }

        if (changed.Count > 0)
        {
            unitOfWork.SetExpectedVersion(product, command.ExpectedVersion);
            unitOfWork.Touch(product);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            var after = (await queries.GetAsync(product.Id, cancellationToken))!;
            await audit.RecordAsync(new AuditEntry("catalog.product.updated", "product", product.Id.ToString(), Before: AuditView(before), After: AuditView(after)), cancellationToken);
            await events.PublishAsync(new ProductUpdated(product.Id, variant.Id, changed, "api"), cancellationToken: cancellationToken);
            return after;
        }

        return before!;
    }

    /// <inheritdoc />
    public Task<Result<ProductDto>> Handle(ArchiveProductCommand command, CancellationToken cancellationToken) =>
        SetArchived(command.Id, archive: true, cancellationToken);

    /// <inheritdoc />
    public Task<Result<ProductDto>> Handle(RestoreProductCommand command, CancellationToken cancellationToken) =>
        SetArchived(command.Id, archive: false, cancellationToken);

    /// <inheritdoc />
    public async Task<Result<Unit>> Handle(DeleteProductCommand command, CancellationToken cancellationToken)
    {
        var product = await products.GetAsync(command.Id, cancellationToken);
        if (product is null)
        {
            return ProductErrors.NotFound();
        }

        var variants = (await products.GetVariantsAsync(product.Id, cancellationToken)).Select(variant => (product, variant)).ToList();
        var now = clock.UtcNow;
        foreach (var (_, variant) in variants)
        {
            variant.SoftDelete(now);
        }

        product.SoftDelete(now);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await audit.RecordAsync(new AuditEntry("catalog.product.deleted", "product", product.Id.ToString(), Before: new { product.Name }), cancellationToken);
        foreach (var (_, variant) in variants)
        {
            await events.PublishAsync(new ProductUpdated(product.Id, variant.Id, ["deleted_at"], "api"), cancellationToken: cancellationToken);
        }

        return Unit.Value;
    }

    /// <inheritdoc />
    public async Task<Result<VariantDto>> Handle(ChangeVariantPriceCommand command, CancellationToken cancellationToken)
    {
        var found = await products.GetVariantAsync(command.VariantId, cancellationToken);
        if (found is null)
        {
            return ProductErrors.VariantNotFound();
        }

        var (variant, product) = found.Value;
        var version = variant.EnsureVersion(command.ExpectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        var before = new { price = variant.Price, cost = variant.Cost };
        var entry = variant.ChangePrice(command.Price, command.Cost, product.AllowZeroPrice, command.Reason, actor.UserId, clock.UtcNow);
        if (entry.IsFailure)
        {
            return entry.Error;
        }

        if (entry.Value is { } history)
        {
            unitOfWork.SetExpectedVersion(variant, command.ExpectedVersion);
            products.AddPriceHistory(history);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await audit.RecordAsync(
                new AuditEntry(
                    "catalog.price.changed",
                    "product_variant",
                    variant.Id.ToString(),
                    Before: before,
                    After: new { price = variant.Price, cost = variant.Cost, reason = history.Reason }),
                cancellationToken);
            await events.PublishAsync(
                new PriceChanged(variant.Id, product.Id, variant.Sku, history.OldPrice, history.NewPrice, history.OldCost, history.NewCost, history.Reason),
                cancellationToken: cancellationToken);
            variant.ClearDomainEvents();
        }

        return (await queries.GetVariantAsync(variant.Id, cancellationToken))!;
    }

    private async Task<Result<ProductDto>> SetArchived(Guid id, bool archive, CancellationToken cancellationToken)
    {
        var product = await products.GetAsync(id, cancellationToken);
        var variant = product is null ? null : await products.GetDefaultVariantAsync(product.Id, cancellationToken);
        if (product is null || variant is null)
        {
            return ProductErrors.NotFound();
        }

        var wasArchived = product.Status == ItemStatus.Archived;
        if (archive == wasArchived)
        {
            return (await queries.GetAsync(id, cancellationToken))!;
        }

        if (archive)
        {
            product.Archive();
            variant.Archive();
        }
        else
        {
            product.Restore();
            variant.Restore();
        }

        unitOfWork.Touch(product);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var dto = (await queries.GetAsync(id, cancellationToken))!;
        await audit.RecordAsync(new AuditEntry(archive ? "catalog.product.archived" : "catalog.product.restored", "product", id.ToString(), After: new { status = dto.Status }), cancellationToken);
        if (archive)
        {
            await events.PublishAsync(new ProductArchived(id, variant.Id, variant.Sku), cancellationToken: cancellationToken);
        }
        else
        {
            await events.PublishAsync(new ProductUpdated(id, variant.Id, ["status"], "api"), cancellationToken: cancellationToken);
        }

        product.ClearDomainEvents();
        return dto;
    }

    /// <summary>Audit trail view: barcode values are left out (long digit strings must not be mistaken for card numbers and redacted).</summary>
    private static object? AuditView(ProductDto? product) => product is null
        ? null
        : new
        {
            id = product.Id,
            name = product.Name,
            category_id = product.CategoryId,
            tax_profile_id = product.TaxProfileId,
            track_stock = product.TrackStock,
            sell_by = product.SellBy,
            uom = product.Uom,
            status = product.Status,
            sku = product.Variant.Sku,
            price = product.Variant.Price,
            cost = product.Variant.Cost,
            barcode_count = product.Variant.Barcodes.Count,
        };

    private async Task<Result> CheckReferences(Guid? categoryId, Guid? taxProfileId, CancellationToken cancellationToken)
    {
        if (categoryId is { } category && await categories.GetAsync(category, cancellationToken) is null)
        {
            return CategoryErrors.Unknown();
        }

        if (taxProfileId is { } profile && !await taxProfiles.IsActiveAsync(profile, cancellationToken))
        {
            return TaxProfileErrors.UnknownProfile();
        }

        return Result.Success();
    }
}
