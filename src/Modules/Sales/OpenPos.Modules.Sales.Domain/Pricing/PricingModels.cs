// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain.Pricing;

/// <summary>Kind of a discount (POS-03 RN-1): a percentage of the base (0-100) or a fixed amount.</summary>
public enum DiscountKind
{
    /// <summary>The percent value.</summary>
    Percent,
    /// <summary>The amount value.</summary>
    Amount,
}

/// <summary>A discount as the user asked for it: the percentage (<c>12.5</c> = 12.5 %) or the amount in the currency.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Value">The value.</param>
public sealed record DiscountInput(DiscountKind Kind, decimal Value);

/// <summary>
/// One tax of the profile that applies to a line, in application order. <see cref="Rate"/> is in percent units (19 = 19 %) for
/// <see cref="TaxRateType.Percent"/> and an amount per unit for <see cref="TaxRateType.FixedPerUnit"/>.
/// </summary>
/// <param name="RateId">The rate identifier.</param>
/// <param name="Name">The name.</param>
/// <param name="Type">The type.</param>
/// <param name="Rate">The rate.</param>
/// <param name="IsCompound">Whether it is compound.</param>
/// <param name="FiscalCode">The fiscal code.</param>
public sealed record TaxRuleInput(Guid RateId, string Name, TaxRateType Type, decimal Rate, bool IsCompound, string? FiscalCode);

/// <summary>A line of the document. <see cref="LineKey"/> is an opaque identifier echoed in the output.</summary>
/// <param name="LineKey">The line key.</param>
/// <param name="UnitPrice">The unit price.</param>
/// <param name="Quantity">The quantity.</param>
/// <param name="Discountable">The discountable.</param>
/// <param name="Discount">The discount.</param>
/// <param name="Taxes">The taxes.</param>
public sealed record PricingLineInput(
    string LineKey,
    decimal UnitPrice,
    decimal Quantity,
    bool Discountable,
    DiscountInput? Discount,
    IReadOnlyList<TaxRuleInput> Taxes);

/// <summary>Everything the engine needs. No I/O, no clock, no configuration lookups: the caller passes the business settings it wants applied.</summary>
/// <param name="Lines">The lines.</param>
/// <param name="DocumentDiscount">The document discount.</param>
/// <param name="PricesIncludeTax">The prices include tax.</param>
/// <param name="MinorUnits">The minor units.</param>
/// <param name="RoundingMode">The rounding mode.</param>
public sealed record PricingRequest(
    IReadOnlyList<PricingLineInput> Lines,
    DiscountInput? DocumentDiscount,
    bool PricesIncludeTax,
    int MinorUnits,
    RoundingMode RoundingMode);

/// <summary>A tax of a priced line: the rule, the amount it was computed on and the (rounded) tax.</summary>
/// <param name="Rule">The rule.</param>
/// <param name="Base">The base.</param>
/// <param name="Amount">The amount.</param>
public sealed record LineTaxResult(TaxRuleInput Rule, decimal Base, decimal Amount);

/// <summary>The priced line.</summary>
/// <param name="LineKey">The line key.</param>
/// <param name="Gross">The gross.</param>
/// <param name="LineDiscount">The line discount.</param>
/// <param name="DocumentDiscountShare">The document discount share.</param>
/// <param name="AmountAfterDiscounts">The amount after discounts.</param>
/// <param name="Net">The net.</param>
/// <param name="TaxAmount">The tax amount.</param>
/// <param name="Total">The total.</param>
/// <param name="Taxes">The taxes.</param>
public sealed record PricedLine(
    string LineKey,
    decimal Gross,
    decimal LineDiscount,
    decimal DocumentDiscountShare,
    decimal AmountAfterDiscounts,
    decimal Net,
    decimal TaxAmount,
    decimal Total,
    IReadOnlyList<LineTaxResult> Taxes);

/// <summary>Tax totals of the document grouped by rate (name, kind, rate and fiscal code).</summary>
/// <param name="RateId">The rate identifier.</param>
/// <param name="Name">The name.</param>
/// <param name="Type">The type.</param>
/// <param name="Rate">The rate.</param>
/// <param name="FiscalCode">The fiscal code.</param>
/// <param name="TaxableBase">The taxable base.</param>
/// <param name="TaxAmount">The tax amount.</param>
public sealed record TaxBreakdownEntry(Guid RateId, string Name, TaxRateType Type, decimal Rate, string? FiscalCode, decimal TaxableBase, decimal TaxAmount);

/// <summary>The pricing result.</summary>
/// <param name="EngineVersion">The engine version.</param>
/// <param name="Lines">The lines.</param>
/// <param name="Subtotal">The subtotal.</param>
/// <param name="DiscountTotal">The discount total.</param>
/// <param name="DocumentDiscountAmount">The document discount amount.</param>
/// <param name="TaxTotal">The tax total.</param>
/// <param name="Total">The total.</param>
/// <param name="Breakdown">The breakdown.</param>
public sealed record PricingResult(
    int EngineVersion,
    IReadOnlyList<PricedLine> Lines,
    decimal Subtotal,
    decimal DiscountTotal,
    decimal DocumentDiscountAmount,
    decimal TaxTotal,
    decimal Total,
    IReadOnlyList<TaxBreakdownEntry> Breakdown);
