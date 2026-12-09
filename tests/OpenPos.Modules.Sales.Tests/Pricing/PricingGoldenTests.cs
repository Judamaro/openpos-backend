// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Tests.Pricing;

/// <summary>Runs every case of <c>pricing-cases.json</c> through the engine and checks the golden file against its sources.</summary>
public sealed class PricingGoldenTests
{
    private static readonly Lazy<PricingCaseFile> File = new(Load);

    public static IEnumerable<object[]> CaseNames() => File.Value.Cases.Select(pricingCase => new object[] { pricingCase.Name });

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

    /// <summary>The copy for the client totals engines (OFF-01, ADR 0017 decision 2): <c>samples/pricing-golden/pricing-cases.json</c>, byte for byte the golden file.</summary>
    private static string ExportPath => Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(SourcePath))))!, "samples", "pricing-golden", "pricing-cases.json");

    private static PricingCaseFile Load()
    {
        if (Environment.GetEnvironmentVariable("OPENPOS_REGENERATE_GOLDEN") == "1")
        {
            var text = JsonSerializer.Serialize(CaseGenerator.BuildFile(), PricingCaseFile.JsonOptions);
            System.IO.File.WriteAllText(SourcePath, text + "\n");
            System.IO.File.WriteAllText(GoldenPath, text + "\n");
            System.IO.File.WriteAllText(ExportPath, text + "\n");
        }

        return JsonSerializer.Deserialize<PricingCaseFile>(System.IO.File.ReadAllText(GoldenPath), PricingCaseFile.JsonOptions)!;
    }

    [Fact]
    public void GoldenFile_Loaded_HasMoreThan220CasesCoveringTheMatrix()
    {
        var cases = File.Value.Cases;
        Assert.True(cases.Count >= 220);
        Assert.Equal(cases.Count, cases.Select(pricingCase => pricingCase.Name).Distinct().Count());
        Assert.Equal(new[] { "COP", "KWD", "USD" }, cases.Select(pricingCase => pricingCase.Currency).Distinct().Order());
        Assert.Contains(cases, pricingCase => pricingCase.PricesIncludeTax);
        Assert.Contains(cases, pricingCase => !pricingCase.PricesIncludeTax);
        Assert.Contains(cases, pricingCase => pricingCase.RoundingMode == "HALF_EVEN");
        Assert.Contains(cases.SelectMany(pricingCase => pricingCase.Lines).SelectMany(line => line.Taxes), tax => tax.Compound);
        Assert.Contains(cases.SelectMany(pricingCase => pricingCase.Lines).SelectMany(line => line.Taxes), tax => tax.Type == "FIXED_PER_UNIT");
        Assert.Contains(cases, pricingCase => pricingCase.DocumentDiscount is not null);
        Assert.Contains(cases, pricingCase => pricingCase.CashRoundingIncrement is not null);
    }

    [Fact]
    public void GoldenFile_ComparedWithGenerator_IsUpToDate()
    {
        var expected = JsonSerializer.Serialize(CaseGenerator.BuildFile(), PricingCaseFile.JsonOptions);
        var actual = System.IO.File.ReadAllText(GoldenPath).TrimEnd();
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void ExportedCopyForTheClients_IsIdenticalToTheGoldenFile()
    {
        // Regenerate both with OPENPOS_REGENERATE_GOLDEN=1 when the cases change.
        Assert.True(System.IO.File.Exists(ExportPath), $"{ExportPath} is missing");
        Assert.Equal(System.IO.File.ReadAllText(SourcePath), System.IO.File.ReadAllText(ExportPath));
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
        var c = File.Value.Cases.Single(pricingCase => pricingCase.Name == name);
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
        [.. c.Lines.Select(line => new PricingLineInput(
            line.Key,
            Dec(line.UnitPrice),
            Dec(line.Quantity),
            line.Discountable,
            ToDiscount(line.Discount),
            [.. line.Taxes.Select(tax => new TaxRuleInput(Guid.Empty, tax.Name, tax.Type == "FIXED_PER_UNIT" ? TaxRateType.FixedPerUnit : TaxRateType.Percent, Dec(tax.Rate), tax.Compound, tax.FiscalCode))]))],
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
        Lines = [.. r.Lines.Select(line => new ExpectedLine
        {
            Key = line.LineKey,
            Gross = line.Gross.ToString(CultureInfo.InvariantCulture),
            LineDiscount = line.LineDiscount.ToString(CultureInfo.InvariantCulture),
            DocumentDiscountShare = line.DocumentDiscountShare.ToString(CultureInfo.InvariantCulture),
            Net = line.Net.ToString(CultureInfo.InvariantCulture),
            Tax = line.TaxAmount.ToString(CultureInfo.InvariantCulture),
            Total = line.Total.ToString(CultureInfo.InvariantCulture),
            Taxes = [.. line.Taxes.Select(tax => new ExpectedTax { Name = tax.Rule.Name, Base = tax.Base.ToString(CultureInfo.InvariantCulture), Amount = tax.Amount.ToString(CultureInfo.InvariantCulture) })],
        })],
        Breakdown = [.. r.Breakdown.Select(breakdownEntry => new ExpectedBreakdown
        {
            Name = breakdownEntry.Name,
            Type = breakdownEntry.Type == TaxRateType.FixedPerUnit ? "FIXED_PER_UNIT" : "PERCENT",
            Rate = breakdownEntry.Rate.ToString(CultureInfo.InvariantCulture),
            FiscalCode = breakdownEntry.FiscalCode,
            TaxableBase = breakdownEntry.TaxableBase.ToString(CultureInfo.InvariantCulture),
            TaxAmount = breakdownEntry.TaxAmount.ToString(CultureInfo.InvariantCulture),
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
