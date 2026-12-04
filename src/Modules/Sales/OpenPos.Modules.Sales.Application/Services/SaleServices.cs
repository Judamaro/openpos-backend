// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Services;

/// <summary>A variant found by id or by code, with what a scale barcode embeds.</summary>
/// <param name="Variant">The variant.</param>
/// <param name="EmbeddedQuantity">The embedded quantity.</param>
/// <param name="EmbeddedPrice">The embedded price.</param>
internal sealed record ResolvedItem(SellableVariant Variant, decimal? EmbeddedQuantity, decimal? EmbeddedPrice);

/// <summary>Resolves what the cashier scanned or picked: a variant id or a code (barcode, SKU, scale barcode) through the catalog contract.</summary>
/// <param name="catalog">The catalog.</param>
internal sealed class VariantResolver(ICatalogReader catalog)
{
    /// <summary>Resolve async.</summary>
    /// <param name="variantId">The variant identifier.</param>
    /// <param name="code">The code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<Result<ResolvedItem>> ResolveAsync(Guid? variantId, string? code, CancellationToken cancellationToken)
    {
        if (variantId is { } id)
        {
            var variant = await catalog.GetVariantAsync(id, cancellationToken);
            if (variant is null || variant.IsDeleted)
            {
                return SaleErrors.VariantNotFound();
            }

            return variant.IsActive
                ? new ResolvedItem(variant, null, null)
                : SaleErrors.VariantInactive(variant.Sku);
        }

        if (string.IsNullOrWhiteSpace(code))
        {
            return SaleErrors.VariantOrCodeRequired();
        }

        var outcome = await catalog.FindByCodeAsync(code.Trim(), cancellationToken);
        if (outcome.CodeAmbiguous)
        {
            return SaleErrors.CodeAmbiguous(code.Trim());
        }

        return outcome.Match is { } match
            ? new ResolvedItem(match.Variant, match.EmbeddedQuantity, match.EmbeddedPrice)
            : SaleErrors.CodeNotFound(code.Trim());
    }
}

/// <summary>Resolves the modifiers a line asks for against the active groups assigned to its product (CAT-05 RN-4).</summary>
/// <param name="catalog">The catalog.</param>
internal sealed class ModifierResolver(ICatalogReader catalog)
{
    /// <summary>Validates the option ids and returns the modifiers in presentation order.</summary>
    /// <param name="productId">The product of the variant being sold.</param>
    /// <param name="optionIds">The option ids the client sent, or null.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The modifiers, or MODIFIERS_INVALID.</returns>
    public async Task<Result<IReadOnlyList<ModifierSpec>>> ResolveAsync(Guid productId, IReadOnlyList<Guid>? optionIds, CancellationToken cancellationToken)
    {
        var groups = await catalog.GetProductModifierGroupsAsync(productId, cancellationToken);
        if (groups.Count == 0 && (optionIds is null || optionIds.Count == 0))
        {
            return Result<IReadOnlyList<ModifierSpec>>.Success([]);
        }

        return ModifierSelection.Resolve(
            [.. groups.Select(group => new ModifierGroupRule(group.GroupId, group.Name, group.MinSelect, group.MaxSelect, [.. group.Options.Select(option => new ModifierOptionRule(option.OptionId, option.Name, option.PriceDelta))]))],
            optionIds);
    }
}

/// <summary>Builds the snapshots of a line: the variant data and the tax profile valid at an instant (CFG-05 RN-3/RN-4).</summary>
/// <param name="taxes">The taxes.</param>
internal sealed class LineSpecFactory(ITaxResolver taxes)
{
    /// <summary>Resolve taxes async.</summary>
    /// <param name="variantId">The variant identifier.</param>
    /// <param name="instant">The instant.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<TaxProfileSnapshot> ResolveTaxesAsync(Guid variantId, DateTimeOffset instant, CancellationToken cancellationToken) =>
        ToSnapshot(await taxes.ResolveAsync(variantId, instant, cancellationToken));

    /// <summary>Build async.</summary>
    /// <param name="variant">The variant.</param>
    /// <param name="unitPrice">The unit price.</param>
    /// <param name="overridden">The overridden.</param>
    /// <param name="instant">The instant.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<LineSpec> BuildAsync(SellableVariant variant, decimal unitPrice, bool overridden, DateTimeOffset instant, CancellationToken cancellationToken) =>
        new(
            variant.VariantId,
            variant.Sku,
            variant.DisplayName,
            unitPrice,
            overridden,
            variant.SellBy,
            string.IsNullOrWhiteSpace(variant.Uom) ? null : variant.Uom,
            variant.NoDiscount,
            await ResolveTaxesAsync(variant.VariantId, instant, cancellationToken));

    /// <summary>Re-resolves the tax profile of every variant of a set of lines at <paramref name="instant"/> (for the completion of a sale, F5b).</summary>
    public async Task<IReadOnlyDictionary<Guid, TaxProfileSnapshot>> ResolveManyAsync(IEnumerable<Guid> variantIds, DateTimeOffset instant, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, TaxProfileSnapshot>();
        foreach (var id in variantIds.Distinct())
        {
            result[id] = await ResolveTaxesAsync(id, instant, cancellationToken);
        }

        return result;
    }

    /// <summary>To snapshot.</summary>
    /// <param name="profile">The profile.</param>
    /// <returns>The result.</returns>
    public static TaxProfileSnapshot ToSnapshot(ResolvedTaxProfile? profile) =>
        profile is null
            ? TaxProfileSnapshot.None
            : new TaxProfileSnapshot(
                profile.ProfileId,
                profile.ProfileName,
                profile.Source.ToString().ToUpperInvariant() switch { "PARENTCATEGORY" => "PARENT_CATEGORY", var other => other },
                [.. profile.Rates.OrderBy(rate => rate.Sequence).Select(rate => new TaxRuleInput(rate.RateId, rate.Name, rate.Type, rate.Rate, rate.IsCompound, rate.FiscalCode))]);
}

/// <summary>The business settings that price a sale (snapshotted into the sale when it is created).</summary>
/// <param name="settings">The settings.</param>
internal sealed class PricingSettingsProvider(IBusinessSettingsReader settings)
{
    /// <inheritdoc />
    public async Task<Result<BusinessSettingsSnapshot>> GetAsync(CancellationToken cancellationToken) =>
        await settings.GetAsync(cancellationToken) is { } snapshot
            ? snapshot
            : SaleErrors.SetupRequired();
}

/// <summary>Loads a sale for a mutation: locks it, checks <c>If-Match</c> and that it exists.</summary>
/// <param name="sales">The sales.</param>
/// <param name="unitOfWork">The unit of work.</param>
internal sealed class SaleAccess(ISaleRepository sales, ISalesUnitOfWork unitOfWork)
{
    /// <summary>Locks the sale and checks <c>If-Match</c> and (by default) that it is still a DRAFT: SALE_NOT_EDITABLE otherwise.</summary>
    public async Task<Result<Sale>> LoadForUpdateAsync(Guid saleId, int expectedVersion, CancellationToken cancellationToken, bool requireDraft = true)
    {
        if (!await sales.LockAsync(saleId, cancellationToken))
        {
            return SaleErrors.SaleNotFound();
        }

        var sale = await sales.GetAsync(saleId, cancellationToken);
        if (sale is null)
        {
            return SaleErrors.SaleNotFound();
        }

        var version = sale.EnsureVersion(expectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        if (requireDraft && !sale.IsEditable)
        {
            return SaleErrors.NotEditable(sale.Status);
        }

        unitOfWork.SetExpectedVersion(sale, expectedVersion);
        return sale;
    }
}

/// <summary>Loads a sale for an operation that has no <c>If-Match</c> (void, reprint, print status): locks the row, so concurrent calls queue up.</summary>
/// <param name="sales">The sales.</param>
internal sealed class SaleLocker(ISaleRepository sales)
{
    /// <summary>Locks the sale row and loads the aggregate.</summary>
    /// <param name="saleId">The sale.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The sale, or SALE NOT_FOUND.</returns>
    public async Task<Result<Sale>> LoadLockedAsync(Guid saleId, CancellationToken cancellationToken) =>
        await sales.LockAsync(saleId, cancellationToken) && await sales.GetAsync(saleId, cancellationToken) is { } sale
            ? sale
            : SaleErrors.SaleNotFound();
}

/// <summary>Builds the <see cref="SaleDto"/> (the customer through the Customers contract).</summary>
/// <param name="customers">The customers.</param>
internal sealed class SaleViewBuilder(ICustomerDirectory customers)
{
    /// <summary>Build async.</summary>
    /// <param name="sale">The sale.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<SaleDto> BuildAsync(Sale sale, CancellationToken cancellationToken)
    {
        var customer = await customers.GetAsync(sale.CustomerId, cancellationToken);
        return SaleDtoMapper.ToDto(
            sale,
            customer is null ? null : new SaleCustomerDto(customer.Id, customer.DisplayName, customer.DocumentType, customer.DocumentNumber, customer.IsSystem));
    }
}

/// <summary>Outcome of the limit check of a discount.</summary>
/// <param name="LimitExceeded">The limit exceeded.</param>
/// <param name="AuthorizedBy">The authorized by.</param>
/// <param name="ViaOverrideToken">The via override token.</param>
/// <param name="EffectivePercent">The effective percent.</param>
/// <param name="LimitPercent">The limit percent.</param>
internal sealed record DiscountAuthorization(bool LimitExceeded, Guid? AuthorizedBy, bool ViaOverrideToken, decimal EffectivePercent, decimal LimitPercent);

/// <summary>
/// POS-03 RN-4: the effective combined discount of each affected line against <c>RoleLimits.MaxDiscountPercent</c>; beyond it the actor
/// needs <c>sales.discount.apply_above_limit</c> or a supervisor override (DISCOUNT_LIMIT_EXCEEDED otherwise).
/// </summary>
/// <param name="actor">The actor.</param>
/// <param name="permissions">The permissions.</param>
internal sealed class DiscountLimitPolicy(ICurrentActor actor, IPermissionEvaluator permissions)
{
    /// <summary>Authorize async.</summary>
    /// <param name="sale">The sale.</param>
    /// <param name="affectedLines">The affected lines.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<Result<DiscountAuthorization>> AuthorizeAsync(Sale sale, IEnumerable<SaleLine> affectedLines, CancellationToken cancellationToken)
    {
        if (actor.RoleLimits.MaxDiscountPercent is not { } limit)
        {
            return new DiscountAuthorization(false, null, false, 0m, 0m);
        }

        var worst = 0m;
        var exceeded = false;
        foreach (var line in affectedLines)
        {
            // The share of a LOYALTY or COUPON document discount does not count against the limit of the role (CLI-03 RN-3 and RN-6).
            var share = sale.DocDiscountSource == DocDiscountSource.Manual ? line.DocumentDiscountShare : 0m;
            var net = line.GrossAmount - line.DiscountAmount - share;
            worst = Math.Max(worst, DiscountLimits.EffectivePercent(line.GrossAmount, net));
            exceeded |= DiscountLimits.Exceeds(line.GrossAmount, net, limit, sale.MinorUnits, sale.RoundingModeSnapshot, share > 0);
        }

        var requested = decimal.Round(worst, 2, MidpointRounding.AwayFromZero);
        if (!exceeded)
        {
            return new DiscountAuthorization(false, null, false, requested, limit);
        }

        var decision = await permissions.RequireOrOverrideAsync(PermissionCodes.SalesDiscountApplyAboveLimit, cancellationToken);
        if (decision.IsFailure)
        {
            return decision.Error.Code == ErrorCodes.Forbidden
                ? SaleErrors.DiscountLimitExceeded(limit, requested)
                : decision.Error;
        }

        return new DiscountAuthorization(true, decision.Value.AuthorizedBy ?? actor.UserId, decision.Value.ViaOverride, requested, limit);
    }
}
