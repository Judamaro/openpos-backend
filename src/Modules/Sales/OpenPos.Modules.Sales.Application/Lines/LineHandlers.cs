// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Lines;

/// <summary>
/// POST /sales/{id}/lines: a variant by id or by scanned code. A code may embed a weight or a price (scale barcodes): the embedded weight is the
/// quantity, an embedded price is divided by the catalog price. An explicit <c>unit_price</c> is a price override (<c>sales.price.override</c>).
/// </summary>
/// <param name="SaleId">The sale identifier.</param>
/// <param name="ExpectedVersion">The expected version.</param>
/// <param name="VariantId">The variant identifier.</param>
/// <param name="Code">The scanned code; exempt from the card-number scan because a Luhn-valid EAN-13 is a legitimate barcode.</param>
/// <param name="Quantity">The quantity.</param>
/// <param name="UnitPrice">The unit price.</param>
/// <param name="Modifiers">The modifier options picked for the line (CAT-05), or null for none.</param>
[Audited(PermissionCodes.SalesPriceOverride)]
public sealed record AddSaleLineCommand(Guid SaleId, int ExpectedVersion, Guid? VariantId, [property: SensitiveDataExempt] string? Code, decimal? Quantity, decimal? UnitPrice, IReadOnlyList<Guid>? Modifiers = null) : ICommand<SaleDto>;

/// <summary>PATCH /sales/{id}/lines/{line_id}: quantity (0 removes the line), unit price (override) and note.</summary>
/// <param name="SaleId">The sale identifier.</param>
/// <param name="LineId">The line identifier.</param>
/// <param name="ExpectedVersion">The expected version.</param>
/// <param name="Quantity">The quantity.</param>
/// <param name="UnitPrice">The unit price.</param>
/// <param name="Note">The note.</param>
[Audited(PermissionCodes.SalesPriceOverride)]
[Audited(PermissionCodes.SalesLineRemoveAfterPrint)]
public sealed record UpdateSaleLineCommand(Guid SaleId, Guid LineId, int ExpectedVersion, decimal? Quantity, decimal? UnitPrice, Patchable<string?> Note) : ICommand<SaleDto>;

/// <summary>Command: remove sale line.</summary>
/// <param name="SaleId">The sale identifier.</param>
/// <param name="LineId">The line identifier.</param>
/// <param name="ExpectedVersion">The expected version.</param>
[Audited(PermissionCodes.SalesLineRemoveAfterPrint)]
public sealed record RemoveSaleLineCommand(Guid SaleId, Guid LineId, int ExpectedVersion) : ICommand<SaleDto>;

/// <summary>Validates the add sale line command.</summary>
internal sealed class AddSaleLineCommandValidator : AbstractValidator<AddSaleLineCommand>
{
    /// <summary>Add sale line command validator.</summary>
    /// <returns>The result.</returns>
    public AddSaleLineCommandValidator()
    {
        RuleFor(command => command).Must(command => (command.VariantId is not null) != !string.IsNullOrWhiteSpace(command.Code))
            .WithName("variant_id").WithMessage("send exactly one of variant_id or code");
        RuleFor(command => command.Code).MaximumLength(64);
        RuleFor(command => command.UnitPrice).GreaterThanOrEqualTo(0m).When(command => command.UnitPrice is not null);
    }
}

/// <summary>Validates the update sale line command.</summary>
internal sealed class UpdateSaleLineCommandValidator : AbstractValidator<UpdateSaleLineCommand>
{
    /// <summary>Update sale line command validator.</summary>
    /// <returns>The result.</returns>
    public UpdateSaleLineCommandValidator()
    {
        RuleFor(command => command).Must(command => command.Quantity is not null || command.UnitPrice is not null || command.Note.IsSet)
            .WithName("body").WithMessage("send quantity, unit_price or note");
        RuleFor(command => command.Quantity).GreaterThanOrEqualTo(0m).When(command => command.Quantity is not null);
        RuleFor(command => command.UnitPrice).GreaterThanOrEqualTo(0m).When(command => command.UnitPrice is not null);
    }
}

/// <summary>Handlers of the line requests.</summary>
/// <param name="access">The access.</param>
/// <param name="unitOfWork">The unit of work.</param>
/// <param name="resolver">The resolver.</param>
/// <param name="specs">The specs.</param>
/// <param name="modifierResolver">The modifier resolver.</param>
/// <param name="catalog">The catalog.</param>
/// <param name="view">The view.</param>
/// <param name="permissions">The permissions.</param>
/// <param name="clock">The clock.</param>
/// <param name="audit">The audit.</param>
internal sealed class LineHandlers(
    SaleAccess access,
    ISalesUnitOfWork unitOfWork,
    VariantResolver resolver,
    LineSpecFactory specs,
    ModifierResolver modifierResolver,
    ICatalogReader catalog,
    SaleViewBuilder view,
    IPermissionEvaluator permissions,
    IClock clock,
    IAuditLog audit) :
    ICommandHandler<AddSaleLineCommand, SaleDto>,
    ICommandHandler<UpdateSaleLineCommand, SaleDto>,
    ICommandHandler<RemoveSaleLineCommand, SaleDto>
{
    public async Task<Result<SaleDto>> Handle(AddSaleLineCommand command, CancellationToken cancellationToken)
    {
        var loaded = await access.LoadForUpdateAsync(command.SaleId, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var sale = loaded.Value;
        var item = await resolver.ResolveAsync(command.VariantId, command.Code, cancellationToken);
        if (item.IsFailure)
        {
            return item.Error;
        }

        var variant = item.Value.Variant;
        var price = variant.Price;
        var overridden = false;
        Guid? authorizedBy = null;
        if (command.UnitPrice is { } requested && requested != variant.Price)
        {
            var decision = await permissions.RequireOrOverrideAsync(PermissionCodes.SalesPriceOverride, cancellationToken);
            if (decision.IsFailure)
            {
                return decision.Error;
            }

            authorizedBy = decision.Value.AuthorizedBy;
            price = requested;
            overridden = true;
        }

        if (price == 0m && !variant.AllowZeroPrice)
        {
            return SaleErrors.ZeroPriceNotAllowed(variant.Sku);
        }

        var quantity = QuantityOf(command.Quantity, item.Value, variant);
        if (quantity.IsFailure)
        {
            return quantity.Error;
        }

        var modifiers = await modifierResolver.ResolveAsync(variant.ProductId, command.Modifiers, cancellationToken);
        if (modifiers.IsFailure)
        {
            return modifiers.Error;
        }

        var now = clock.UtcNow;
        var spec = await specs.BuildAsync(variant, price, overridden, now, cancellationToken);
        var added = sale.AddLine(spec, quantity.Value, modifiers.Value, now);
        if (added.IsFailure)
        {
            return added.Error;
        }

        if (overridden)
        {
            await audit.RecordAsync(
                new AuditEntry(
                    "sale.line.unit_price_overridden",
                    "sale",
                    sale.Id.ToString(),
                    Before: new { unit_price = variant.Price },
                    After: new { line_id = added.Value.Id, variant_id = variant.VariantId, unit_price = price },
                    AuthorizedBy: authorizedBy,
                    BranchId: sale.BranchId),
                cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await view.BuildAsync(sale, cancellationToken);
    }

    public async Task<Result<SaleDto>> Handle(UpdateSaleLineCommand command, CancellationToken cancellationToken)
    {
        var loaded = await access.LoadForUpdateAsync(command.SaleId, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var sale = loaded.Value;
        var line = sale.Lines.FirstOrDefault(line => line.Id == command.LineId);
        if (line is null)
        {
            return SaleErrors.LineNotFound();
        }

        if (line.IsModifier)
        {
            return SaleErrors.LineIsModifier();
        }

        var now = clock.UtcNow;
        if (command.UnitPrice is { } newPrice && newPrice != line.UnitPrice)
        {
            var priced = await OverridePriceAsync(sale, line, newPrice, now, cancellationToken);
            if (priced.IsFailure)
            {
                return priced.Error;
            }
        }

        if (command.Note.IsSet)
        {
            var noted = sale.SetLineNote(line.Id, command.Note.Value, now);
            if (noted.IsFailure)
            {
                return noted.Error;
            }
        }

        if (command.Quantity is { } quantity)
        {
            if (quantity == 0m)
            {
                var removed = await RemoveAsync(sale, line, now, cancellationToken);
                if (removed.IsFailure)
                {
                    return removed.Error;
                }
            }
            else
            {
                var changed = sale.ChangeQuantity(line.Id, quantity, now);
                if (changed.IsFailure)
                {
                    return changed.Error;
                }
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await view.BuildAsync(sale, cancellationToken);
    }

    public async Task<Result<SaleDto>> Handle(RemoveSaleLineCommand command, CancellationToken cancellationToken)
    {
        var loaded = await access.LoadForUpdateAsync(command.SaleId, command.ExpectedVersion, cancellationToken);
        if (loaded.IsFailure)
        {
            return loaded.Error;
        }

        var sale = loaded.Value;
        var line = sale.Lines.FirstOrDefault(line => line.Id == command.LineId);
        if (line is null)
        {
            return SaleErrors.LineNotFound();
        }

        if (line.IsModifier)
        {
            return SaleErrors.LineIsModifier();
        }

        var removed = await RemoveAsync(sale, line, clock.UtcNow, cancellationToken);
        if (removed.IsFailure)
        {
            return removed.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await view.BuildAsync(sale, cancellationToken);
    }

    /// <summary>POS-01 RN-4: once the pre-bill was printed, removing a line needs <c>sales.line.remove_after_print</c> (override allowed).</summary>
    private async Task<Result> RemoveAsync(Sale sale, SaleLine line, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (sale.PreBillPrintedAt is not null)
        {
            var decision = await permissions.RequireOrOverrideAsync(PermissionCodes.SalesLineRemoveAfterPrint, cancellationToken);
            if (decision.IsFailure)
            {
                return decision.Error;
            }

            await audit.RecordAsync(
                new AuditEntry(
                    "sale.line.removed_after_print",
                    "sale",
                    sale.Id.ToString(),
                    Before: new { line_id = line.Id, line.Sku, line.Quantity, line.Total },
                    AuthorizedBy: decision.Value.AuthorizedBy,
                    BranchId: sale.BranchId),
                cancellationToken);
        }

        return sale.RemoveLine(line.Id, now);
    }

    private async Task<Result> OverridePriceAsync(Sale sale, SaleLine line, decimal newPrice, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var decision = await permissions.RequireOrOverrideAsync(PermissionCodes.SalesPriceOverride, cancellationToken);
        if (decision.IsFailure)
        {
            return decision.Error;
        }

        if (newPrice == 0m)
        {
            var variant = await catalog.GetVariantAsync(line.VariantId, cancellationToken);
            if (variant is null || !variant.AllowZeroPrice)
            {
                return SaleErrors.ZeroPriceNotAllowed(line.Sku);
            }
        }

        var previous = line.UnitPrice;
        var changed = sale.OverrideUnitPrice(line.Id, newPrice, now);
        if (changed.IsFailure)
        {
            return changed;
        }

        await audit.RecordAsync(
            new AuditEntry(
                "sale.line.unit_price_overridden",
                "sale",
                sale.Id.ToString(),
                Before: new { line_id = line.Id, unit_price = previous },
                After: new { line_id = line.Id, variant_id = line.VariantId, unit_price = newPrice },
                AuthorizedBy: decision.Value.AuthorizedBy,
                BranchId: sale.BranchId),
            cancellationToken);
        return Result.Success();
    }

    private static Result<decimal> QuantityOf(decimal? requested, ResolvedItem item, SellableVariant variant)
    {
        if (requested is { } explicitQuantity)
        {
            return explicitQuantity;
        }

        if (item.EmbeddedQuantity is { } weight)
        {
            return weight;
        }

        if (item.EmbeddedPrice is { } embeddedPrice)
        {
            // A price-embedded scale code carries the total to pay: the weight is that total over the unit price.
            return variant.Price > 0
                ? decimal.Round(embeddedPrice / variant.Price, 3, MidpointRounding.AwayFromZero)
                : SaleErrors.EmbeddedPriceWithoutPrice();
        }

        return 1m;
    }
}
