// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Application.Suppliers;

/// <summary>Handlers of the products of a supplier (COM-01 RN-3): the paged list and the upsert with the single-preferred-supplier rule.</summary>
/// <param name="suppliers">Supplier repository.</param>
/// <param name="supplierProducts">Supplier product repository.</param>
/// <param name="queries">Read side.</param>
/// <param name="catalog">Reads variant data from the Catalog module.</param>
/// <param name="unitOfWork">Unit of work of the module.</param>
internal sealed class SupplierProductHandlers(
    ISupplierRepository suppliers,
    ISupplierProductRepository supplierProducts,
    ISupplierQueries queries,
    ICatalogReader catalog,
    IPurchasingUnitOfWork unitOfWork) :
    IQueryHandler<ListSupplierProductsQuery, CursorPage<SupplierProductDto>>,
    ICommandHandler<UpsertSupplierProductsCommand, IReadOnlyList<SupplierProductDto>>
{
    private const int MaxItems = 500;

    /// <inheritdoc />
    public async Task<Result<CursorPage<SupplierProductDto>>> Handle(ListSupplierProductsQuery query, CancellationToken cancellationToken)
    {
        if (await suppliers.GetAsync(query.SupplierId, cancellationToken) is null)
        {
            return SupplierErrors.NotFound();
        }

        return await queries.ListProductsAsync(query.SupplierId, PageLimits.Normalize(query.Limit), query.Cursor, query.Sort, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<SupplierProductDto>>> Handle(UpsertSupplierProductsCommand command, CancellationToken cancellationToken)
    {
        if (await suppliers.GetAsync(command.SupplierId, cancellationToken) is null)
        {
            return SupplierErrors.NotFound();
        }

        var items = command.Items ?? [];
        if (items.Count > MaxItems || (items.Count == 0 && !command.Replace))
        {
            return Error.Validation("items", $"between 1 and {MaxItems} items are required", "out_of_range");
        }

        var seen = new HashSet<Guid>();
        for (var index = 0; index < items.Count; index++)
        {
            if (items[index].VariantId == Guid.Empty)
            {
                return SupplierErrors.VariantRequired(index);
            }

            if (!seen.Add(items[index].VariantId))
            {
                return SupplierErrors.VariantRepeated(index);
            }
        }

        var variants = await catalog.GetVariantsAsync([.. seen], cancellationToken);
        for (var index = 0; index < items.Count; index++)
        {
            if (!variants.TryGetValue(items[index].VariantId, out var variant) || variant.IsDeleted)
            {
                return SupplierErrors.UnknownVariant(index);
            }
        }

        // The preference is shared by every supplier of a variant: serialize the writers of these variants before reading the rows.
        await supplierProducts.LockVariantsAsync(seen, cancellationToken);
        var own = (await supplierProducts.ListOfSupplierAsync(command.SupplierId, cancellationToken)).ToDictionary(product => product.VariantId);
        var preferredIds = items.Where(item => item.IsPreferred == true).Select(item => item.VariantId).ToList();
        var competing = preferredIds.Count == 0 ? [] : await supplierProducts.ListOfVariantsAsync(preferredIds, cancellationToken);

        // The unique index of the preferred supplier is not deferrable: the previous preferred suppliers are demoted and saved before the new ones are promoted.
        var demoted = false;
        foreach (var other in competing.Where(product => product.SupplierId != command.SupplierId && product.IsPreferred))
        {
            other.ClearPreferred();
            demoted = true;
        }

        if (demoted)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        for (var index = 0; index < items.Count; index++)
        {
            var item = items[index];
            if (own.TryGetValue(item.VariantId, out var existing))
            {
                var changed = existing.SetSupplierSku(item.SupplierSku);
                if (changed.IsFailure)
                {
                    unitOfWork.DiscardChanges();
                    return changed.Error.WithDetail($"items[{index}]: {changed.Error.Detail}");
                }
            }
            else
            {
                var created = SupplierProduct.Create(command.SupplierId, item.VariantId, item.SupplierSku, isPreferred: false);
                if (created.IsFailure)
                {
                    unitOfWork.DiscardChanges();
                    return SupplierErrors.SupplierSkuTooLong(index);
                }

                existing = created.Value;
                own[item.VariantId] = existing;
                supplierProducts.Add(existing);
                competing = [.. competing, existing];
            }

            if (item.IsPreferred == true)
            {
                existing.MakePreferred(competing.Where(product => product.VariantId == item.VariantId));
            }
            else if (item.IsPreferred == false)
            {
                existing.ClearPreferred();
            }
        }

        if (command.Replace)
        {
            foreach (var product in own.Values.Where(product => !seen.Contains(product.VariantId)))
            {
                supplierProducts.Remove(product);
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result<IReadOnlyList<SupplierProductDto>>.Success(await queries.GetProductsAsync(command.SupplierId, [.. items.Select(item => item.VariantId)], cancellationToken));
    }
}
