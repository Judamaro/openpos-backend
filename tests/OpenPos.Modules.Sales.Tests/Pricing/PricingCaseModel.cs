// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Tests.Pricing;

/// <summary>The golden file <c>pricing-cases.json</c>. Every number is a string so no case depends on a floating point parse.</summary>
public sealed class PricingCaseFile
{
    public int EngineVersion { get; set; }

    public List<PricingCase> Cases { get; set; } = [];

    public static JsonSerializerOptions JsonOptions { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}

public sealed class PricingCase
{
    public string Name { get; set; } = string.Empty;

    /// <summary><c>tdd</c> (written by hand from the spec) or <c>generated</c> (expected values from the reference implementation).</summary>
    public string Source { get; set; } = string.Empty;

    public string Currency { get; set; } = "COP";

    public int MinorUnits { get; set; }

    public string RoundingMode { get; set; } = "HALF_UP";

    public bool PricesIncludeTax { get; set; }

    public CaseDiscount? DocumentDiscount { get; set; }

    public string? CashRoundingIncrement { get; set; }

    public List<CaseLine> Lines { get; set; } = [];

    public CaseExpected Expected { get; set; } = new();
}

public sealed class CaseDiscount
{
    public string Kind { get; set; } = "PERCENT";

    public string Value { get; set; } = "0";
}

public sealed class CaseTax
{
    public string Name { get; set; } = string.Empty;

    public string Type { get; set; } = "PERCENT";

    public string Rate { get; set; } = "0";

    public bool Compound { get; set; }

    public string? FiscalCode { get; set; }
}

public sealed class CaseLine
{
    public string Key { get; set; } = string.Empty;

    public string UnitPrice { get; set; } = "0";

    public string Quantity { get; set; } = "1";

    public bool Discountable { get; set; } = true;

    public CaseDiscount? Discount { get; set; }

    public List<CaseTax> Taxes { get; set; } = [];
}

public sealed class CaseExpected
{
    public string Subtotal { get; set; } = "0";

    public string DiscountTotal { get; set; } = "0";

    public string TaxTotal { get; set; } = "0";

    public string Total { get; set; } = "0";

    public string? CashRoundingAdjustment { get; set; }

    public List<ExpectedLine> Lines { get; set; } = [];

    public List<ExpectedBreakdown> Breakdown { get; set; } = [];
}

public sealed class ExpectedLine
{
    public string Key { get; set; } = string.Empty;

    public string Gross { get; set; } = "0";

    public string LineDiscount { get; set; } = "0";

    public string DocumentDiscountShare { get; set; } = "0";

    public string Net { get; set; } = "0";

    public string Tax { get; set; } = "0";

    public string Total { get; set; } = "0";

    public List<ExpectedTax> Taxes { get; set; } = [];
}

public sealed class ExpectedTax
{
    public string Name { get; set; } = string.Empty;

    public string Base { get; set; } = "0";

    public string Amount { get; set; } = "0";
}

public sealed class ExpectedBreakdown
{
    public string Name { get; set; } = string.Empty;

    public string Type { get; set; } = "PERCENT";

    public string Rate { get; set; } = "0";

    public string? FiscalCode { get; set; }

    public string TaxableBase { get; set; } = "0";

    public string TaxAmount { get; set; } = "0";
}
