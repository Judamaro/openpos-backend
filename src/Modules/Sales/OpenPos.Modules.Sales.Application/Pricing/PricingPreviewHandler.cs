// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Pricing;

/// <summary>The preview tax input.</summary>
/// <param name="Name">The name.</param>
/// <param name="Type">The type.</param>
/// <param name="Rate">The rate.</param>
/// <param name="IsCompound">Whether it is compound.</param>
/// <param name="FiscalCode">The fiscal code.</param>
public sealed record PreviewTaxInput(string? Name, TaxRateType? Type, decimal Rate, bool IsCompound, string? FiscalCode);

/// <summary>The preview discount input.</summary>
/// <param name="Type">The type.</param>
/// <param name="Value">The value.</param>
public sealed record PreviewDiscountInput(DiscountKind Type, decimal Value);

/// <summary>A line to price: a variant (price and taxes come from the catalog) or an explicit unit price with its taxes.</summary>
/// <param name="VariantId">The variant identifier.</param>
/// <param name="UnitPrice">The unit price.</param>
/// <param name="Quantity">The quantity.</param>
/// <param name="Taxes">The taxes.</param>
/// <param name="NoDiscount">The no discount.</param>
/// <param name="Discount">The discount.</param>
/// <param name="Modifiers">The modifier options picked for a variant line (CAT-05); each is priced as a sub-line listed after it.</param>
public sealed record PreviewLineInput(
    Guid? VariantId,
    decimal? UnitPrice,
    decimal? Quantity,
    IReadOnlyList<PreviewTaxInput>? Taxes,
    bool? NoDiscount,
    PreviewDiscountInput? Discount,
    IReadOnlyList<Guid>? Modifiers = null);

/// <summary>POST /pricing/preview (POS-04): runs the totals engine without persisting anything.</summary>
/// <param name="Lines">The lines.</param>
/// <param name="DocumentDiscount">The document discount.</param>
/// <param name="PricesIncludeTax">The prices include tax.</param>
public sealed record PricingPreviewQuery(IReadOnlyList<PreviewLineInput> Lines, PreviewDiscountInput? DocumentDiscount, bool? PricesIncludeTax) : IQuery<PricingPreviewDto>;

/// <summary>Response model: preview tax.</summary>
/// <param name="Name">The name.</param>
/// <param name="Type">The type.</param>
/// <param name="Rate">The rate.</param>
/// <param name="FiscalCode">The fiscal code.</param>
/// <param name="Base">The base.</param>
/// <param name="Amount">The amount.</param>
public sealed record PreviewTaxDto(
    string Name,
    TaxRateType Type,
    [property: RateString] decimal Rate,
    string? FiscalCode,
    [property: MoneyString] decimal Base,
    [property: MoneyString] decimal Amount);

/// <summary>Response model: preview line.</summary>
/// <param name="Index">The index.</param>
/// <param name="VariantId">The variant identifier.</param>
/// <param name="UnitPrice">The unit price.</param>
/// <param name="Quantity">The quantity.</param>
/// <param name="GrossAmount">The gross amount.</param>
/// <param name="LineDiscount">The line discount.</param>
/// <param name="DocumentDiscountShare">The document discount share.</param>
/// <param name="NetAmount">The net amount.</param>
/// <param name="TaxAmount">The tax amount.</param>
/// <param name="Total">The total.</param>
/// <param name="Taxes">The taxes.</param>
/// <param name="IsModifier">Whether the line is the sub-line of a modifier (listed after its parent line).</param>
/// <param name="ParentIndex">The index of the parent line of a modifier sub-line, or null.</param>
/// <param name="ModifierOptionId">The catalog option of a modifier sub-line, or null.</param>
/// <param name="Name">The name of the modifier of a sub-line, or null.</param>
public sealed record PreviewLineDto(
    int Index,
    Guid? VariantId,
    [property: MoneyString] decimal UnitPrice,
    [property: QuantityString] decimal Quantity,
    [property: MoneyString] decimal GrossAmount,
    [property: MoneyString] decimal LineDiscount,
    [property: MoneyString] decimal DocumentDiscountShare,
    [property: MoneyString] decimal NetAmount,
    [property: MoneyString] decimal TaxAmount,
    [property: MoneyString] decimal Total,
    IReadOnlyList<PreviewTaxDto> Taxes,
    bool IsModifier = false,
    int? ParentIndex = null,
    Guid? ModifierOptionId = null,
    string? Name = null);

/// <summary>Response model: preview breakdown.</summary>
/// <param name="Name">The name.</param>
/// <param name="Type">The type.</param>
/// <param name="Rate">The rate.</param>
/// <param name="FiscalCode">The fiscal code.</param>
/// <param name="TaxableBase">The taxable base.</param>
/// <param name="TaxAmount">The tax amount.</param>
public sealed record PreviewBreakdownDto(
    string Name,
    TaxRateType Type,
    [property: RateString] decimal Rate,
    string? FiscalCode,
    [property: MoneyString] decimal TaxableBase,
    [property: MoneyString] decimal TaxAmount);

/// <summary>Response model: pricing preview.</summary>
/// <param name="EngineVersion">The engine version.</param>
/// <param name="Currency">The currency.</param>
/// <param name="PricesIncludeTax">The prices include tax.</param>
/// <param name="Lines">The lines.</param>
/// <param name="Subtotal">The subtotal.</param>
/// <param name="DiscountTotal">The discount total.</param>
/// <param name="DocumentDiscountAmount">The document discount amount.</param>
/// <param name="TaxTotal">The tax total.</param>
/// <param name="Total">The total.</param>
/// <param name="TaxBreakdown">The tax breakdown.</param>
/// <param name="CashRoundingAdjustment">The cash rounding adjustment.</param>
/// <param name="PayableInCash">The payable in cash.</param>
public sealed record PricingPreviewDto(
    int EngineVersion,
    string Currency,
    bool PricesIncludeTax,
    IReadOnlyList<PreviewLineDto> Lines,
    [property: MoneyString] decimal Subtotal,
    [property: MoneyString] decimal DiscountTotal,
    [property: MoneyString] decimal DocumentDiscountAmount,
    [property: MoneyString] decimal TaxTotal,
    [property: MoneyString] decimal Total,
    IReadOnlyList<PreviewBreakdownDto> TaxBreakdown,
    [property: MoneyString] decimal CashRoundingAdjustment,
    [property: MoneyString] decimal PayableInCash);

/// <summary>Handler of the pricing preview request.</summary>
/// <param name="pricing">The pricing.</param>
/// <param name="resolver">The resolver.</param>
/// <param name="specs">The specs.</param>
/// <param name="modifierResolver">The modifier resolver.</param>
/// <param name="clock">The clock.</param>
internal sealed class PricingPreviewHandler(
    PricingSettingsProvider pricing,
    VariantResolver resolver,
    LineSpecFactory specs,
    ModifierResolver modifierResolver,
    IClock clock) : IQueryHandler<PricingPreviewQuery, PricingPreviewDto>
{
    public async Task<Result<PricingPreviewDto>> Handle(PricingPreviewQuery query, CancellationToken cancellationToken)
    {
        if (query.Lines.Count == 0)
        {
            return SaleErrors.PreviewWithoutLines();
        }

        if (query.Lines.Count > QuantityRules.MaxLines)
        {
            return SaleErrors.PreviewLineLimitExceeded();
        }

        var settings = await pricing.GetAsync(cancellationToken);
        if (settings.IsFailure)
        {
            return settings.Error;
        }

        var now = clock.UtcNow;
        var inputs = new List<PricingLineInput>(query.Lines.Count);
        var variantIds = new List<Guid?>();
        var subLines = new List<(int? ParentIndex, Guid? OptionId, string? Name)>();
        for (var i = 0; i < query.Lines.Count; i++)
        {
            var built = await BuildLineAsync(inputs.Count, i, query.Lines[i], now, cancellationToken);
            if (built.IsFailure)
            {
                return built.Error;
            }

            var parentIndex = inputs.Count + 1;
            inputs.Add(built.Value.Input);
            variantIds.Add(built.Value.VariantId);
            subLines.Add((null, null, null));
            foreach (var modifier in built.Value.Modifiers)
            {
                inputs.Add(new PricingLineInput(
                    (inputs.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    modifier.PriceDelta,
                    built.Value.Input.Quantity,
                    built.Value.Input.Discountable,
                    null,
                    modifier.PriceDelta == 0m ? [] : built.Value.Input.Taxes));
                variantIds.Add(built.Value.VariantId);
                subLines.Add((parentIndex, modifier.OptionId, modifier.Name));
            }
        }

        var documentDiscount = query.DocumentDiscount is null ? null : ToDiscount(query.DocumentDiscount, "document_discount");
        if (documentDiscount?.IsFailure == true)
        {
            return documentDiscount.Error;
        }

        var included = query.PricesIncludeTax ?? settings.Value.PricesIncludeTax;
        var result = PricingEngine.Calculate(new PricingRequest(inputs, documentDiscount?.Value, included, settings.Value.CurrencyMinorUnits, settings.Value.RoundingMode));
        var adjustment = CashRounding.Adjustment(result.Total, settings.Value.CashRoundingIncrement, settings.Value.RoundingMode);

        return new PricingPreviewDto(
            result.EngineVersion,
            settings.Value.BaseCurrency,
            included,
            [.. result.Lines.Select((line, i) => new PreviewLineDto(
                i + 1,
                variantIds[i],
                inputs[i].UnitPrice,
                inputs[i].Quantity,
                line.Gross,
                line.LineDiscount,
                line.DocumentDiscountShare,
                line.Net,
                line.TaxAmount,
                line.Total,
                [.. line.Taxes.Select(tax => new PreviewTaxDto(tax.Rule.Name, tax.Rule.Type, tax.Rule.Rate, tax.Rule.FiscalCode, tax.Base, tax.Amount))],
                subLines[i].ParentIndex is not null,
                subLines[i].ParentIndex,
                subLines[i].OptionId,
                subLines[i].Name))],
            result.Subtotal,
            result.DiscountTotal,
            result.DocumentDiscountAmount,
            result.TaxTotal,
            result.Total,
            [.. result.Breakdown.Select(entry => new PreviewBreakdownDto(entry.Name, entry.Type, entry.Rate, entry.FiscalCode, entry.TaxableBase, entry.TaxAmount))],
            adjustment,
            result.Total + adjustment);
    }

    private async Task<Result<(PricingLineInput Input, Guid? VariantId, IReadOnlyList<ModifierSpec> Modifiers)>> BuildLineAsync(int position, int index, PreviewLineInput line, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var field = $"lines[{index}]";
        IReadOnlyList<ModifierSpec> modifiers = [];
        decimal unitPrice;
        var sellBy = SellBy.Weight;
        var noDiscount = line.NoDiscount ?? false;
        IReadOnlyList<TaxRuleInput> taxes;
        Guid? variantId = null;

        if (line.VariantId is { } id)
        {
            var item = await resolver.ResolveAsync(id, null, cancellationToken);
            if (item.IsFailure)
            {
                return item.Error;
            }

            var variant = item.Value.Variant;
            var resolved = await modifierResolver.ResolveAsync(variant.ProductId, line.Modifiers, cancellationToken);
            if (resolved.IsFailure)
            {
                return resolved.Error;
            }

            modifiers = resolved.Value;
            variantId = id;
            unitPrice = line.UnitPrice ?? variant.Price;
            sellBy = variant.SellBy;
            noDiscount = line.NoDiscount ?? variant.NoDiscount;
            taxes = line.Taxes is { } explicitTaxes
                ? ToRules(explicitTaxes)
                : (await specs.ResolveTaxesAsync(id, now, cancellationToken)).Rules;
        }
        else if (line.UnitPrice is { } price)
        {
            if (line.Modifiers is { Count: > 0 })
            {
                return Error.Validation($"{field}.modifiers", "modifiers need a variant", "modifiers_need_variant");
            }

            unitPrice = price;
            taxes = ToRules(line.Taxes ?? []);
        }
        else
        {
            return SaleErrors.PreviewLineWithoutPrice($"{field}.unit_price");
        }

        if (unitPrice < 0 || decimal.Round(unitPrice, 4) != unitPrice)
        {
            return SaleErrors.InvalidUnitPrice($"{field}.unit_price");
        }

        var quantity = line.Quantity ?? 1m;
        var valid = QuantityRules.Validate(quantity, sellBy);
        if (valid.IsFailure)
        {
            return valid.Error;
        }

        DiscountInput? discount = null;
        if (line.Discount is { } requested)
        {
            var parsed = ToDiscount(requested, $"{field}.discount");
            if (parsed.IsFailure)
            {
                return parsed.Error;
            }

            discount = parsed.Value;
        }

        return (new PricingLineInput((position + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), unitPrice, quantity, !noDiscount, discount, taxes), variantId, modifiers);
    }

    private static IReadOnlyList<TaxRuleInput> ToRules(IReadOnlyList<PreviewTaxInput> taxes) =>
        [.. taxes.Select((tax, i) => new TaxRuleInput(Guid.Empty, string.IsNullOrWhiteSpace(tax.Name) ? $"TAX {i + 1}" : tax.Name.Trim(), tax.Type ?? TaxRateType.Percent, tax.Rate, tax.IsCompound, tax.FiscalCode))];

    private static Result<DiscountInput> ToDiscount(PreviewDiscountInput input, string field) =>
        input.Type == DiscountKind.Percent
            ? input.Value is > 0 and <= 100 ? new DiscountInput(input.Type, input.Value) : SaleErrors.InvalidPercentage($"{field}.value")
            : input.Value > 0 ? new DiscountInput(input.Type, input.Value) : SaleErrors.InvalidDiscountAmount($"{field}.value");
}
