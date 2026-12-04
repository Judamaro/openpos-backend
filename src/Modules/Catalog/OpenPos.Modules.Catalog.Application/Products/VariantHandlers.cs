// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Application.Products;

/// <summary>Replaces the option definition of a product (CAT-02 RN-2).</summary>
/// <param name="ProductId">The product.</param>
/// <param name="ExpectedVersion">The version of the product the client saw (<c>If-Match</c>).</param>
/// <param name="Options">The complete definition: the axes in order, each with its values in order.</param>
public sealed record SetProductOptionsCommand(Guid ProductId, int ExpectedVersion, IReadOnlyList<OptionInput> Options) : ICommand<ProductDto>;

/// <summary>Adds a variant to a product with options (CAT-02 RN-4).</summary>
/// <param name="ProductId">The product.</param>
/// <param name="Sku">The SKU; generated from the category prefix when blank.</param>
/// <param name="Price">The selling price.</param>
/// <param name="Cost">The cost; 0 when null.</param>
/// <param name="LowStockThreshold">The low-stock threshold, or null.</param>
/// <param name="Barcodes">The barcodes, or null for none.</param>
/// <param name="OptionValues">The value of every axis by axis name.</param>
public sealed record CreateVariantCommand(
    Guid ProductId,
    [property: SensitiveDataExempt] string? Sku,
    decimal Price,
    decimal? Cost,
    decimal? LowStockThreshold,
    IReadOnlyList<BarcodeInput>? Barcodes,
    IReadOnlyDictionary<string, string>? OptionValues) : ICommand<VariantDto>;

/// <summary>Creates the combinations of option values that do not have a variant yet (CAT-02 RN-5).</summary>
/// <param name="ProductId">The product.</param>
/// <param name="Price">The selling price of the new variants.</param>
/// <param name="Cost">The cost of the new variants.</param>
public sealed record GenerateVariantsCommand(Guid ProductId, decimal Price, decimal Cost) : ICommand<ProductDto>;

/// <summary>Updates the SKU, threshold, barcodes and option values of a variant (CAT-02 RN-6).</summary>
/// <param name="VariantId">The variant.</param>
/// <param name="ExpectedVersion">The version of the variant the client saw (<c>If-Match</c>).</param>
/// <param name="Sku">The new SKU, or null to keep it.</param>
/// <param name="LowStockThreshold">The new low-stock threshold.</param>
/// <param name="Barcodes">The complete barcode set, or null to keep the current one.</param>
/// <param name="OptionValues">The new value of every axis by axis name, or null to keep the current ones.</param>
public sealed record UpdateVariantCommand(
    Guid VariantId,
    int ExpectedVersion,
    [property: SensitiveDataExempt] string? Sku,
    Patchable<decimal?> LowStockThreshold,
    IReadOnlyList<BarcodeInput>? Barcodes,
    IReadOnlyDictionary<string, string>? OptionValues) : ICommand<VariantDto>;

/// <summary>Archives a variant (it leaves the POS search and cannot be sold).</summary>
/// <param name="VariantId">The variant.</param>
public sealed record ArchiveVariantCommand(Guid VariantId) : ICommand<VariantDto>;

/// <summary>Restores an archived variant.</summary>
/// <param name="VariantId">The variant.</param>
public sealed record RestoreVariantCommand(Guid VariantId) : ICommand<VariantDto>;

/// <summary>Makes an active variant the default one of its product.</summary>
/// <param name="VariantId">The variant.</param>
public sealed record MakeVariantDefaultCommand(Guid VariantId) : ICommand<VariantDto>;

/// <summary>Handles the options and variants of a product (CAT-02). The product is the concurrency root: every command takes its row lock first.</summary>
/// <param name="products">The product repository.</param>
/// <param name="categories">The category repository.</param>
/// <param name="skuSequence">The SKU sequence.</param>
/// <param name="queries">The product read side.</param>
/// <param name="unitOfWork">The unit of work.</param>
/// <param name="audit">The audit log.</param>
/// <param name="events">The event bus.</param>
internal sealed class VariantHandlers(
    IProductRepository products,
    ICategoryRepository categories,
    ISkuSequence skuSequence,
    IProductQueries queries,
    ICatalogUnitOfWork unitOfWork,
    IAuditLog audit,
    IEventBus events) :
    ICommandHandler<SetProductOptionsCommand, ProductDto>,
    ICommandHandler<CreateVariantCommand, VariantDto>,
    ICommandHandler<GenerateVariantsCommand, ProductDto>,
    ICommandHandler<UpdateVariantCommand, VariantDto>,
    ICommandHandler<ArchiveVariantCommand, VariantDto>,
    ICommandHandler<RestoreVariantCommand, VariantDto>,
    ICommandHandler<MakeVariantDefaultCommand, VariantDto>
{
    /// <inheritdoc />
    public async Task<Result<ProductDto>> Handle(SetProductOptionsCommand command, CancellationToken cancellationToken)
    {
        if (!await products.LockAsync(command.ProductId, cancellationToken))
        {
            return ProductErrors.NotFound();
        }

        var product = (await products.GetAsync(command.ProductId, cancellationToken))!;
        var version = product.EnsureVersion(command.ExpectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        var options = await products.GetOptionsAsync(product.Id, cancellationToken);
        var variants = await products.GetVariantsAsync(product.Id, cancellationToken);
        var before = OptionsView(options);
        var used = variants.SelectMany(variant => variant.OptionValues.Select(item => item.ValueId)).ToHashSet();
        var applied = OptionDefinition.Apply(product.Id, options, used, variants.Count, command.Options);
        if (applied.IsFailure)
        {
            return applied.Error;
        }

        var change = applied.Value;
        if (!change.HasChanges)
        {
            return (await queries.GetAsync(product.Id, cancellationToken))!;
        }

        var touched = new HashSet<ProductVariant>();
        if (change.AddedOptions.Count > 0)
        {
            products.AddOptions(change.AddedOptions);
        }

        if (change.Defined)
        {
            // The default variant takes the first value of every new axis (CAT-02 RN-2).
            var first = change.AddedOptions.Select(option => new OptionSelection(option, option.Values.OrderBy(value => value.SortOrder).First())).ToList();
            var target = variants.FirstOrDefault(variant => variant.IsDefault) ?? variants.FirstOrDefault();
            if (target is not null && target.AssignOptionValues(first))
            {
                touched.Add(target);
            }
        }

        if (change.Cleared)
        {
            foreach (var variant in variants.Where(variant => variant.OptionValues.Count > 0).ToList())
            {
                variant.ClearOptionValues();
                touched.Add(variant);
            }

            products.RemoveOptions(change.RemovedOptions);
        }

        if (change.RemovedValues.Count > 0)
        {
            products.RemoveOptionValues(change.RemovedValues);
        }

        if (change.Renamed)
        {
            // Variants show the text of their values in their suffix, so a rename or reorder rewrites it.
            foreach (var variant in variants.Where(variant => variant.OptionValues.Count > 0))
            {
                if (variant.RefreshSuffix(SelectionOf(variant, options)))
                {
                    touched.Add(variant);
                }
            }
        }

        unitOfWork.SetExpectedVersion(product, command.ExpectedVersion);
        unitOfWork.Touch(product);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var after = await products.GetOptionsAsync(product.Id, cancellationToken);
        var defaultVariant = variants.FirstOrDefault(variant => variant.IsDefault) ?? variants[0];
        await audit.RecordAsync(
            new AuditEntry("catalog.product.options_updated", "product", product.Id.ToString(), Before: new { options = before }, After: new { options = OptionsView(after) }),
            cancellationToken);
        await events.PublishAsync(new ProductUpdated(product.Id, defaultVariant.Id, ["options"], "api"), cancellationToken: cancellationToken);
        foreach (var variant in touched.Where(variant => !change.Defined || variant.Id != defaultVariant.Id))
        {
            await events.PublishAsync(new VariantUpdated(variant.Id, product.Id, variant.Sku, ["name_suffix"]), cancellationToken: cancellationToken);
        }

        return (await queries.GetAsync(product.Id, cancellationToken))!;
    }

    /// <inheritdoc />
    public async Task<Result<VariantDto>> Handle(CreateVariantCommand command, CancellationToken cancellationToken)
    {
        if (!await products.LockAsync(command.ProductId, cancellationToken))
        {
            return ProductErrors.NotFound();
        }

        var product = (await products.GetAsync(command.ProductId, cancellationToken))!;
        var options = await products.GetOptionsAsync(product.Id, cancellationToken);
        if (options.Count == 0)
        {
            return ProductErrors.ProductHasNoOptions();
        }

        var variants = await products.GetVariantsAsync(product.Id, cancellationToken);
        var capacity = VariantCombinations.EnsureCapacity(variants.Count, 1);
        if (capacity.IsFailure)
        {
            return capacity.Error;
        }

        var selections = VariantCombinations.Resolve(options, command.OptionValues);
        if (selections.IsFailure)
        {
            return selections.Error;
        }

        var taken = CheckCombinationFree(variants, selections.Value, null);
        if (taken.IsFailure)
        {
            return taken.Error;
        }

        var sku = command.Sku;
        if (string.IsNullOrWhiteSpace(sku))
        {
            sku = await ProductRules.GenerateSkuAsync(categories, products, skuSequence, product.CategoryId, cancellationToken);
        }
        else if (await products.SkuExistsAsync(sku.Trim(), null, cancellationToken))
        {
            return ProductErrors.SkuTaken(sku.Trim());
        }

        var barcodes = ProductRules.ParseBarcodes(command.Barcodes);
        if (barcodes.IsFailure)
        {
            return barcodes.Error;
        }

        var free = await ProductRules.EnsureBarcodesFree(products, barcodes.Value, null, cancellationToken);
        if (free.IsFailure)
        {
            return free.Error;
        }

        var created = ProductVariant.CreateWithOptions(product.Id, sku, command.Price, command.Cost ?? 0m, product.AllowZeroPrice, command.LowStockThreshold, selections.Value);
        if (created.IsFailure)
        {
            return created.Error;
        }

        var variant = created.Value;
        var set = variant.SetBarcodes(barcodes.Value);
        if (set.IsFailure)
        {
            return set.Error;
        }

        products.AddVariant(variant);
        unitOfWork.Touch(product);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var dto = (await queries.GetVariantAsync(variant.Id, cancellationToken))!;
        await audit.RecordAsync(new AuditEntry("catalog.variant.created", "product_variant", variant.Id.ToString(), After: AuditView(dto, product.Id)), cancellationToken);
        await events.PublishAsync(new VariantCreated(variant.Id, product.Id, variant.Sku, variant.NameSuffix), cancellationToken: cancellationToken);
        return dto;
    }

    /// <inheritdoc />
    public async Task<Result<ProductDto>> Handle(GenerateVariantsCommand command, CancellationToken cancellationToken)
    {
        if (!await products.LockAsync(command.ProductId, cancellationToken))
        {
            return ProductErrors.NotFound();
        }

        var product = (await products.GetAsync(command.ProductId, cancellationToken))!;
        var options = await products.GetOptionsAsync(product.Id, cancellationToken);
        if (options.Count == 0)
        {
            return ProductErrors.ProductHasNoOptions();
        }

        var money = ProductVariant.ValidateMoney(command.Price, command.Cost, product.AllowZeroPrice);
        if (money.IsFailure)
        {
            return money.Error;
        }

        var variants = await products.GetVariantsAsync(product.Id, cancellationToken);
        var missing = VariantCombinations.Missing(options, variants.Select(variant => variant.CombinationKey()).ToHashSet());
        var capacity = VariantCombinations.EnsureCapacity(variants.Count, missing.Count);
        if (capacity.IsFailure)
        {
            return capacity.Error;
        }

        if (missing.Count == 0)
        {
            return (await queries.GetAsync(product.Id, cancellationToken))!;
        }

        var created = new List<ProductVariant>();
        foreach (var selections in missing)
        {
            var sku = await ProductRules.GenerateSkuAsync(categories, products, skuSequence, product.CategoryId, cancellationToken);
            var variant = ProductVariant.CreateWithOptions(product.Id, sku, command.Price, command.Cost, product.AllowZeroPrice, null, selections);
            if (variant.IsFailure)
            {
                return variant.Error;
            }

            products.AddVariant(variant.Value);
            created.Add(variant.Value);
        }

        unitOfWork.Touch(product);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        await audit.RecordAsync(
            new AuditEntry(
                "catalog.variants.generated",
                "product",
                product.Id.ToString(),
                After: new { count = created.Count, price = command.Price, cost = command.Cost, variants = created.Select(variant => new { id = variant.Id, sku = variant.Sku, name_suffix = variant.NameSuffix }) }),
            cancellationToken);
        foreach (var variant in created)
        {
            await events.PublishAsync(new VariantCreated(variant.Id, product.Id, variant.Sku, variant.NameSuffix), cancellationToken: cancellationToken);
        }

        return (await queries.GetAsync(product.Id, cancellationToken))!;
    }

    /// <inheritdoc />
    public async Task<Result<VariantDto>> Handle(UpdateVariantCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.VariantId, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var (product, variants, variant) = loaded.Value;
        var version = variant.EnsureVersion(command.ExpectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        var before = await queries.GetVariantAsync(variant.Id, cancellationToken);
        var changed = new List<string>();

        if (command.Sku is not null && !string.Equals(command.Sku.Trim(), variant.Sku, StringComparison.OrdinalIgnoreCase)
            && await products.SkuExistsAsync(command.Sku.Trim(), variant.Id, cancellationToken))
        {
            return ProductErrors.SkuTaken(command.Sku.Trim());
        }

        var updated = variant.Update(new VariantPatch(command.Sku, default, command.LowStockThreshold));
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        changed.AddRange(updated.Value);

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

        if (command.OptionValues is not null)
        {
            var options = await products.GetOptionsAsync(product.Id, cancellationToken);
            if (options.Count == 0)
            {
                return ProductErrors.ProductHasNoOptions();
            }

            var selections = VariantCombinations.Resolve(options, command.OptionValues);
            if (selections.IsFailure)
            {
                return selections.Error;
            }

            var taken = CheckCombinationFree(variants, selections.Value, variant.Id);
            if (taken.IsFailure)
            {
                return taken.Error;
            }

            if (variant.AssignOptionValues(selections.Value))
            {
                changed.Add("option_values");
                changed.Add("name_suffix");
            }
        }

        if (changed.Count == 0)
        {
            return before!;
        }

        unitOfWork.SetExpectedVersion(variant, command.ExpectedVersion);
        unitOfWork.Touch(variant);
        unitOfWork.Touch(product);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var after = (await queries.GetVariantAsync(variant.Id, cancellationToken))!;
        await audit.RecordAsync(new AuditEntry("catalog.variant.updated", "product_variant", variant.Id.ToString(), Before: AuditView(before, product.Id), After: AuditView(after, product.Id)), cancellationToken);
        await events.PublishAsync(new VariantUpdated(variant.Id, product.Id, variant.Sku, changed), cancellationToken: cancellationToken);
        return after;
    }

    /// <inheritdoc />
    public async Task<Result<VariantDto>> Handle(ArchiveVariantCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.VariantId, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var (product, variants, variant) = loaded.Value;
        if (variant.Status == ItemStatus.Archived)
        {
            return (await queries.GetVariantAsync(variant.Id, cancellationToken))!;
        }

        var allowed = variant.CanArchive(variants.Count(other => other.Id != variant.Id && other.Status == ItemStatus.Active));
        if (allowed.IsFailure)
        {
            return allowed.Error;
        }

        variant.Archive();
        unitOfWork.Touch(product);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var dto = (await queries.GetVariantAsync(variant.Id, cancellationToken))!;
        await audit.RecordAsync(new AuditEntry("catalog.variant.archived", "product_variant", variant.Id.ToString(), After: new { sku = variant.Sku, status = dto.Status }), cancellationToken);
        await events.PublishAsync(new VariantArchived(variant.Id, product.Id, variant.Sku), cancellationToken: cancellationToken);
        return dto;
    }

    /// <inheritdoc />
    public async Task<Result<VariantDto>> Handle(RestoreVariantCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.VariantId, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var (product, _, variant) = loaded.Value;
        if (variant.Status == ItemStatus.Active)
        {
            return (await queries.GetVariantAsync(variant.Id, cancellationToken))!;
        }

        variant.Restore();
        unitOfWork.Touch(product);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var dto = (await queries.GetVariantAsync(variant.Id, cancellationToken))!;
        await audit.RecordAsync(new AuditEntry("catalog.variant.restored", "product_variant", variant.Id.ToString(), After: new { sku = variant.Sku, status = dto.Status }), cancellationToken);
        await events.PublishAsync(new VariantRestored(variant.Id, product.Id, variant.Sku), cancellationToken: cancellationToken);
        return dto;
    }

    /// <inheritdoc />
    public async Task<Result<VariantDto>> Handle(MakeVariantDefaultCommand command, CancellationToken cancellationToken)
    {
        var loaded = await LoadAsync(command.VariantId, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var (product, variants, variant) = loaded.Value;
        if (variant.IsDefault)
        {
            return (await queries.GetVariantAsync(variant.Id, cancellationToken))!;
        }

        var made = variant.MakeDefault();
        if (made.IsFailure)
        {
            return made.Error;
        }

        var previous = variants.Where(other => other.Id != variant.Id && other.IsDefault).ToList();
        foreach (var other in previous)
        {
            other.LoseDefault();
        }

        unitOfWork.Touch(product);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var dto = (await queries.GetVariantAsync(variant.Id, cancellationToken))!;
        await audit.RecordAsync(
            new AuditEntry("catalog.variant.default_changed", "product_variant", variant.Id.ToString(), Before: new { previous_default = previous.Select(other => other.Id) }, After: new { sku = variant.Sku, is_default = true }),
            cancellationToken);
        foreach (var changed in previous.Append(variant))
        {
            await events.PublishAsync(new VariantUpdated(changed.Id, product.Id, changed.Sku, ["is_default"]), cancellationToken: cancellationToken);
        }

        return dto;
    }

    private static Result CheckCombinationFree(IReadOnlyList<ProductVariant> variants, IReadOnlyList<OptionSelection> selections, Guid? exceptVariantId)
    {
        var key = VariantCombinations.Key(selections.Select(selection => selection.Value.Id));
        return variants.Any(other => other.Id != exceptVariantId && other.CombinationKey() == key)
            ? ProductErrors.VariantCombinationTaken(VariantCombinations.Suffix(selections))
            : Result.Success();
    }

    private static IReadOnlyList<OptionSelection> SelectionOf(ProductVariant variant, IReadOnlyList<ProductOption> options) =>
        [.. variant.OptionValues
            .Select(item =>
            {
                var option = options.First(candidate => candidate.Id == item.OptionId);
                return new OptionSelection(option, option.Values.First(value => value.Id == item.ValueId));
            })
            .OrderBy(selection => selection.Option.Position)];

    private static object OptionsView(IReadOnlyList<ProductOption> options) =>
        options.Select(option => new { name = option.Name, position = option.Position, values = option.Values.OrderBy(value => value.SortOrder).Select(value => value.Value).ToList() }).ToList();

    private static object? AuditView(VariantDto? variant, Guid productId) => variant is null
        ? null
        : new
        {
            id = variant.Id,
            product_id = productId,
            sku = variant.Sku,
            name_suffix = variant.NameSuffix,
            price = variant.Price,
            cost = variant.Cost,
            is_default = variant.IsDefault,
            status = variant.Status,
            low_stock_threshold = variant.LowStockThreshold,
            barcode_count = variant.Barcodes.Count,
            option_values = variant.OptionValues.Select(item => new { option = item.Option, value = item.Value }).ToList(),
        };

    /// <summary>Takes the product lock first, then loads everything tracked, so the decision is made on the state after any competing request committed.</summary>
    private async Task<Result<(Product Product, IReadOnlyList<ProductVariant> Variants, ProductVariant Variant)>> LoadAsync(Guid variantId, CancellationToken cancellationToken)
    {
        if (await products.FindProductIdOfVariantAsync(variantId, cancellationToken) is not { } productId || !await products.LockAsync(productId, cancellationToken))
        {
            return ProductErrors.VariantNotFound();
        }

        var product = (await products.GetAsync(productId, cancellationToken))!;
        var variants = await products.GetVariantsAsync(productId, cancellationToken);
        return variants.FirstOrDefault(candidate => candidate.Id == variantId) is { } variant
            ? (product, variants, variant)
            : ProductErrors.VariantNotFound();
    }
}
