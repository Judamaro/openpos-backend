// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Auditing;
using OpenPos.Application.Abstractions.Events;
using OpenPos.Application.Abstractions.Messaging;
using OpenPos.Application.Abstractions.Pagination;
using OpenPos.Application.Abstractions.Security;
using OpenPos.Modules.Catalog.Application.Abstractions;
using OpenPos.Modules.Catalog.Contracts.Events;
using OpenPos.Modules.Catalog.Domain;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.Security;
using OpenPos.SharedKernel.Time;
using OpenPos.SharedKernel.ValueObjects;

namespace OpenPos.Modules.Catalog.Application.Products;

public sealed record CreateVariantInput(Guid? Id, [property: SensitiveDataExempt] string? Sku, string? NameSuffix, decimal Price, decimal? Cost, decimal? LowStockThreshold, IReadOnlyList<BarcodeInput>? Barcodes);

public sealed record CreateProductCommand(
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
    CreateVariantInput Variant) : ICommand<ProductDto>;

public sealed record UpdateProductCommand(Guid Id, int ExpectedVersion, ProductPatch Patch, VariantPatch? Variant, IReadOnlyList<BarcodeInput>? Barcodes) : ICommand<ProductDto>;

public sealed record ArchiveProductCommand(Guid Id) : ICommand<ProductDto>;

public sealed record RestoreProductCommand(Guid Id) : ICommand<ProductDto>;

public sealed record DeleteProductCommand(Guid Id) : ICommand;

public sealed record GetProductQuery(Guid Id) : IQuery<ProductDto>;

public sealed record ListProductsQuery(ProductListFilter Filter) : IQuery<CursorPage<ProductDto>>;

/// <summary>PUT /variants/{id}/price: sensitive (★), audited with before and after, appends to price_history and publishes <c>price.changed</c>.</summary>
[Audited(PermissionCodes.CatalogPricesUpdate)]
public sealed record ChangeVariantPriceCommand(Guid VariantId, int ExpectedVersion, decimal Price, decimal? Cost, string? Reason) : ICommand<VariantDto>;

public sealed record ListPriceHistoryQuery(Guid VariantId, int? Limit, string? Cursor) : IQuery<CursorPage<PriceHistoryDto>>;

/// <summary>Shared validation of barcodes and references used by the create/update handlers and the importer.</summary>
internal static class ProductRules
{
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
                    return Error.Validation("barcodes", $"unknown symbology '{input.Symbology}'", "invalid_symbology");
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
    public static async Task<Result> EnsureBarcodesFree(IProductRepository products, IReadOnlyList<Barcode> barcodes, Guid? variantId, CancellationToken cancellationToken)
    {
        if (barcodes.Count == 0)
        {
            return Result.Success();
        }

        var owners = await products.FindBarcodeOwnersAsync([.. barcodes.Select(b => b.Value)], cancellationToken);
        var clash = owners.FirstOrDefault(o => o.VariantId != variantId);
        return clash is null
            ? Result.Success()
            : Error.From(ErrorCodes.BarcodeTaken, detail: $"The barcode {clash.Code} already belongs to SKU {clash.Sku}").WithExtension("sku", clash.Sku).WithExtension("barcode", clash.Code);
    }
}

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
    public async Task<Result<ProductDto>> Handle(GetProductQuery query, CancellationToken cancellationToken) =>
        await queries.GetAsync(query.Id, cancellationToken) is { } product ? product : Error.NotFound("Product not found");

    public async Task<Result<CursorPage<ProductDto>>> Handle(ListProductsQuery query, CancellationToken cancellationToken) =>
        await queries.ListAsync(query.Filter with { Limit = PageLimits.Normalize(query.Filter.Limit) }, cancellationToken);

    public async Task<Result<CursorPage<PriceHistoryDto>>> Handle(ListPriceHistoryQuery query, CancellationToken cancellationToken)
    {
        if (await queries.GetVariantAsync(query.VariantId, cancellationToken) is null)
        {
            return Error.NotFound("Variant not found");
        }

        return await queries.PriceHistoryAsync(query.VariantId, PageLimits.Normalize(query.Limit), query.Cursor, cancellationToken);
    }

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
            sku = await GenerateSku(command.CategoryId, cancellationToken);
        }
        else if (await products.SkuExistsAsync(sku.Trim(), null, cancellationToken))
        {
            return Error.From(ErrorCodes.SkuTaken, detail: $"The SKU {sku.Trim()} is already in use");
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

    public async Task<Result<ProductDto>> Handle(UpdateProductCommand command, CancellationToken cancellationToken)
    {
        var product = await products.GetAsync(command.Id, cancellationToken);
        var variant = product is null ? null : await products.GetDefaultVariantAsync(product.Id, cancellationToken);
        if (product is null || variant is null)
        {
            return Error.NotFound("Product not found");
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
            return Error.From(ErrorCodes.ZeroPriceNotAllowed, detail: "The variant price is zero; change the price before disallowing zero prices");
        }

        if (command.Variant is { } patch)
        {
            if (patch.Sku is not null && !string.Equals(patch.Sku.Trim(), variant.Sku, StringComparison.OrdinalIgnoreCase)
                && await products.SkuExistsAsync(patch.Sku.Trim(), variant.Id, cancellationToken))
            {
                return Error.From(ErrorCodes.SkuTaken, detail: $"The SKU {patch.Sku.Trim()} is already in use");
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

            var current = variant.Barcodes.Select(b => b.Code).Order().ToList();
            var set = variant.SetBarcodes(barcodes.Value);
            if (set.IsFailure)
            {
                return set.Error;
            }

            if (!current.SequenceEqual(variant.Barcodes.Select(b => b.Code).Order()))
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

    public Task<Result<ProductDto>> Handle(ArchiveProductCommand command, CancellationToken cancellationToken) => SetArchived(command.Id, archive: true, cancellationToken);

    public Task<Result<ProductDto>> Handle(RestoreProductCommand command, CancellationToken cancellationToken) => SetArchived(command.Id, archive: false, cancellationToken);

    public async Task<Result<Unit>> Handle(DeleteProductCommand command, CancellationToken cancellationToken)
    {
        var product = await products.GetAsync(command.Id, cancellationToken);
        if (product is null)
        {
            return Error.NotFound("Product not found");
        }

        var variants = await products.GetByVariantIdsAsync([.. (await products.GetDefaultVariantAsync(product.Id, cancellationToken) is { } v ? [v.Id] : Array.Empty<Guid>())], cancellationToken);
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

    public async Task<Result<VariantDto>> Handle(ChangeVariantPriceCommand command, CancellationToken cancellationToken)
    {
        var found = await products.GetVariantAsync(command.VariantId, cancellationToken);
        if (found is null)
        {
            return Error.NotFound("Variant not found");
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
            return Error.NotFound("Product not found");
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
    private static object? AuditView(ProductDto? p) => p is null
        ? null
        : new
        {
            id = p.Id,
            name = p.Name,
            category_id = p.CategoryId,
            tax_profile_id = p.TaxProfileId,
            track_stock = p.TrackStock,
            sell_by = p.SellBy,
            uom = p.Uom,
            status = p.Status,
            sku = p.Variant.Sku,
            price = p.Variant.Price,
            cost = p.Variant.Cost,
            barcode_count = p.Variant.Barcodes.Count,
        };

    private async Task<Result> CheckReferences(Guid? categoryId, Guid? taxProfileId, CancellationToken cancellationToken)
    {
        if (categoryId is { } category && await categories.GetAsync(category, cancellationToken) is null)
        {
            return Error.Validation("category_id", "the category does not exist", "unknown_category");
        }

        if (taxProfileId is { } profile && !await taxProfiles.IsActiveAsync(profile, cancellationToken))
        {
            return Error.Validation("tax_profile_id", "the tax profile does not exist or is inactive", "unknown_tax_profile");
        }

        return Result.Success();
    }

    private async Task<string> GenerateSku(Guid? categoryId, CancellationToken cancellationToken)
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
