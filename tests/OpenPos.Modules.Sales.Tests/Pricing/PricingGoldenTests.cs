// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Tests.Pricing;

/// <summary>Runs every case of <c>pricing-cases.json</c> through the engine and checks the golden file against its sources.</summary>
public sealed class PricingGoldenTests
{
    private static readonly Lazy<PricingCaseFile> File = new(Load);

    public static IEnumerable<object[]> CaseNames() => File.Value.Cases.Select(c => new object[] { c.Name });

    private static string GoldenPath => Path.Combine(AppContext.BaseDirectory, "Pricing", "pricing-cases.json");

    private static string SourcePath
    {
        get
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null && !System.IO.File.Exists(Path.Combine(directory.FullName, "OpenPos.slnx")))
            {
                directory = directory.Parent;
            }

            return Path.Combine(directory!.FullName, "tests", "OpenPos.Modules.Sales.Tests", "Pricing", "pricing-cases.json");
        }
    }

    private static PricingCaseFile Load()
    {
        if (Environment.GetEnvironmentVariable("OPENPOS_REGENERATE_GOLDEN") == "1")
        {
            var text = JsonSerializer.Serialize(CaseGenerator.BuildFile(), PricingCaseFile.JsonOptions);
            System.IO.File.WriteAllText(SourcePath, text + "\n");
            System.IO.File.WriteAllText(GoldenPath, text + "\n");
        }

        return JsonSerializer.Deserialize<PricingCaseFile>(System.IO.File.ReadAllText(GoldenPath), PricingCaseFile.JsonOptions)!;
    }

    [Fact]
    public void GoldenFile_Loaded_HasMoreThan220CasesCoveringTheMatrix()
    {
        var cases = File.Value.Cases;
        Assert.True(cases.Count >= 220);
        Assert.Equal(cases.Count, cases.Select(c => c.Name).Distinct().Count());
        Assert.Equal(["COP", "KWD", "USD"], cases.Select(c => c.Currency).Distinct().Order());
        Assert.Contains(cases, c => c.PricesIncludeTax);
        Assert.Contains(cases, c => !c.PricesIncludeTax);
        Assert.Contains(cases, c => c.RoundingMode == "HALF_EVEN");
        Assert.Contains(cases.SelectMany(c => c.Lines).SelectMany(l => l.Taxes), t => t.Compound);
        Assert.Contains(cases.SelectMany(c => c.Lines).SelectMany(l => l.Taxes), t => t.Type == "FIXED_PER_UNIT");
        Assert.Contains(cases, c => c.DocumentDiscount is not null);
        Assert.Contains(cases, c => c.CashRoundingIncrement is not null);
    }

    [Fact]
    public void GoldenFile_ComparedWithGenerator_IsUpToDate()
    {
        var expected = JsonSerializer.Serialize(CaseGenerator.BuildFile(), PricingCaseFile.JsonOptions);
        var actual = System.IO.File.ReadAllText(GoldenPath).TrimEnd();
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void ReferenceImplementation_WithHandWrittenCases_AgreesWithExpectedValues()
    {
        foreach (var c in HandwrittenCases.All())
        {
            var reference = ReferencePricing.Calculate(c);
            AssertSame(c.Name + " (reference)", c.Expected, reference, strictLines: false);
        }
    }

    [Theory]
    [MemberData(nameof(CaseNames))]
    public void Calculate_WithGoldenCase_ProducesExpectedTotals(string name)
    {
        var c = File.Value.Cases.Single(x => x.Name == name);
        var result = PricingEngine.Calculate(ToRequest(c));
        var actual = FromResult(c, result);
        AssertSame(c.Name, c.Expected, actual, strictLines: true);
        Assert.Equal(PricingEngine.EngineVersion, result.EngineVersion);

        if (c.Expected.CashRoundingAdjustment is { } adjustment)
        {
            var mode = c.RoundingMode == "HALF_EVEN" ? RoundingMode.HalfEven : RoundingMode.HalfUp;
            Assert.Equal(Dec(adjustment), CashRounding.Adjustment(result.Total, Dec(c.CashRoundingIncrement!), mode));
        }
    }

    internal static PricingRequest ToRequest(PricingCase c) => new(
        [.. c.Lines.Select(l => new PricingLineInput(
            l.Key,
            Dec(l.UnitPrice),
            Dec(l.Quantity),
            l.Discountable,
            ToDiscount(l.Discount),
            [.. l.Taxes.Select(t => new TaxRuleInput(Guid.Empty, t.Name, t.Type == "FIXED_PER_UNIT" ? TaxRateType.FixedPerUnit : TaxRateType.Percent, Dec(t.Rate), t.Compound, t.FiscalCode))]))],
        ToDiscount(c.DocumentDiscount),
        c.PricesIncludeTax,
        c.MinorUnits,
        c.RoundingMode == "HALF_EVEN" ? RoundingMode.HalfEven : RoundingMode.HalfUp);

    private static DiscountInput? ToDiscount(CaseDiscount? d) =>
        d is null ? null : new DiscountInput(d.Kind == "PERCENT" ? DiscountKind.Percent : DiscountKind.Amount, Dec(d.Value));

    private static CaseExpected FromResult(PricingCase c, PricingResult r) => new()
    {
        Subtotal = r.Subtotal.ToString(CultureInfo.InvariantCulture),
        DiscountTotal = r.DiscountTotal.ToString(CultureInfo.InvariantCulture),
        TaxTotal = r.TaxTotal.ToString(CultureInfo.InvariantCulture),
        Total = r.Total.ToString(CultureInfo.InvariantCulture),
        Lines = [.. r.Lines.Select(l => new ExpectedLine
        {
            Key = l.LineKey,
            Gross = l.Gross.ToString(CultureInfo.InvariantCulture),
            LineDiscount = l.LineDiscount.ToString(CultureInfo.InvariantCulture),
            DocumentDiscountShare = l.DocumentDiscountShare.ToString(CultureInfo.InvariantCulture),
            Net = l.Net.ToString(CultureInfo.InvariantCulture),
            Tax = l.TaxAmount.ToString(CultureInfo.InvariantCulture),
            Total = l.Total.ToString(CultureInfo.InvariantCulture),
            Taxes = [.. l.Taxes.Select(t => new ExpectedTax { Name = t.Rule.Name, Base = t.Base.ToString(CultureInfo.InvariantCulture), Amount = t.Amount.ToString(CultureInfo.InvariantCulture) })],
        })],
        Breakdown = [.. r.Breakdown.Select(b => new ExpectedBreakdown
        {
            Name = b.Name,
            Type = b.Type == TaxRateType.FixedPerUnit ? "FIXED_PER_UNIT" : "PERCENT",
            Rate = b.Rate.ToString(CultureInfo.InvariantCulture),
            FiscalCode = b.FiscalCode,
            TaxableBase = b.TaxableBase.ToString(CultureInfo.InvariantCulture),
            TaxAmount = b.TaxAmount.ToString(CultureInfo.InvariantCulture),
        })],
    };

    private static void AssertSame(string name, CaseExpected expected, CaseExpected actual, bool strictLines)
    {
        Assert.Equal(Dec(expected.Subtotal), Dec(actual.Subtotal));
        Assert.Equal(Dec(expected.DiscountTotal), Dec(actual.DiscountTotal));
        Assert.Equal(Dec(expected.TaxTotal), Dec(actual.TaxTotal));
        Assert.Equal(Dec(expected.Total), Dec(actual.Total));
        if (expected.CashRoundingAdjustment is not null && actual.CashRoundingAdjustment is not null)
        {
            Assert.Equal(Dec(expected.CashRoundingAdjustment), Dec(actual.CashRoundingAdjustment));
        }

        if (strictLines || expected.Lines.Count > 0)
        {
            Assert.Equal(expected.Lines.Count, actual.Lines.Count);
        }

        for (var i = 0; i < expected.Lines.Count; i++)
        {
            var e = expected.Lines[i];
            var a = actual.Lines[i];
            var at = $"{name}: line {e.Key}";
            Assert.Equal(Dec(e.Gross), Dec(a.Gross));
            Assert.Equal(Dec(e.LineDiscount), Dec(a.LineDiscount));
            Assert.Equal(Dec(e.DocumentDiscountShare), Dec(a.DocumentDiscountShare));
            Assert.Equal(Dec(e.Net), Dec(a.Net));
            Assert.Equal(Dec(e.Tax), Dec(a.Tax));
            Assert.Equal(Dec(e.Total), Dec(a.Total));
            if (e.Taxes.Count > 0)
            {
                Assert.Equal(e.Taxes.Count, a.Taxes.Count);
                for (var t = 0; t < e.Taxes.Count; t++)
                {
                    Assert.Equal(e.Taxes[t].Name, a.Taxes[t].Name);
                    Assert.Equal(Dec(e.Taxes[t].Base), Dec(a.Taxes[t].Base));
                    Assert.Equal(Dec(e.Taxes[t].Amount), Dec(a.Taxes[t].Amount));
                }
            }
        }

        if (expected.Breakdown.Count > 0)
        {
            Assert.Equal(expected.Breakdown.Count, actual.Breakdown.Count);
            for (var i = 0; i < expected.Breakdown.Count; i++)
            {
                Assert.Equal(expected.Breakdown[i].Name, actual.Breakdown[i].Name);
                Assert.Equal(Dec(expected.Breakdown[i].Rate), Dec(actual.Breakdown[i].Rate));
                Assert.Equal(expected.Breakdown[i].FiscalCode, actual.Breakdown[i].FiscalCode);
                Assert.Equal(Dec(expected.Breakdown[i].TaxableBase), Dec(actual.Breakdown[i].TaxableBase));
                Assert.Equal(Dec(expected.Breakdown[i].TaxAmount), Dec(actual.Breakdown[i].TaxAmount));
            }
        }
    }

    private static decimal Dec(string text) => decimal.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
}
