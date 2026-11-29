// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain;

/// <summary>A tax applied to a line (<c>sale_line_taxes</c>): a copy of the rate with the base and the amount (CFG-05 RN-5).</summary>
public sealed class SaleLineTax
{
    /// <summary>Required by Entity Framework Core.</summary>
    private SaleLineTax()
    {
    }

    /// <summary>Gets the id.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the sale line identifier.</summary>
    public Guid SaleLineId { get; private set; }

    /// <summary>Gets the tax rate identifier.</summary>
    public Guid TaxRateId { get; private set; }

    /// <summary>Gets the sequence.</summary>
    public int Sequence { get; private set; }

    /// <summary>Gets the name.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets the type.</summary>
    public TaxRateType Type { get; private set; }

    /// <summary>Gets the rate.</summary>
    public decimal Rate { get; private set; }

    /// <summary>Gets a value indicating whether it is compound.</summary>
    public bool IsCompound { get; private set; }

    /// <summary>Gets the fiscal code.</summary>
    public string? FiscalCode { get; private set; }

    /// <summary>Gets the base.</summary>
    public decimal Base { get; private set; }

    /// <summary>Gets the amount.</summary>
    public decimal Amount { get; private set; }

    internal static SaleLineTax Create(Guid lineId, int sequence, LineTaxResult result)
    {
        var tax = new SaleLineTax { Id = Guid.CreateVersion7(), SaleLineId = lineId };
        tax.Apply(sequence, result);
        return tax;
    }

    internal bool Matches(int sequence, TaxRuleInput rule) =>
        Sequence == sequence && TaxRateId == rule.RateId && Name == rule.Name && Type == rule.Type && Rate == rule.Rate && IsCompound == rule.IsCompound && FiscalCode == rule.FiscalCode;

    internal void Apply(int sequence, LineTaxResult result)
    {
        Sequence = sequence;
        TaxRateId = result.Rule.RateId;
        Name = result.Rule.Name;
        Type = result.Rule.Type;
        Rate = result.Rule.Rate;
        IsCompound = result.Rule.IsCompound;
        FiscalCode = result.Rule.FiscalCode;
        Base = result.Base;
        Amount = result.Amount;
    }

    /// <summary>To result.</summary>
    /// <returns>The result.</returns>
    public LineTaxResult ToResult() => new(new TaxRuleInput(TaxRateId, Name, Type, Rate, IsCompound, FiscalCode), Base, Amount);
}
