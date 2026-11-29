// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Tests.Pricing;

/// <summary>Invariants of the engine over random documents (fixed seed: a failure reproduces).</summary>
public sealed class PricingPropertyTests
{
    private const int Iterations = 4000;

    private static readonly TaxRuleInput[] Rules =
    [
        new(Guid.Parse("00000000-0000-0000-0000-000000000001"), "IVA 19%", TaxRateType.Percent, 19m, false, "01"),
        new(Guid.Parse("00000000-0000-0000-0000-000000000002"), "IVA 5%", TaxRateType.Percent, 5m, false, "01"),
        new(Guid.Parse("00000000-0000-0000-0000-000000000003"), "INC 8%", TaxRateType.Percent, 8m, false, "04"),
        new(Guid.Parse("00000000-0000-0000-0000-000000000004"), "Sobretasa 4%", TaxRateType.Percent, 4m, true, null),
        new(Guid.Parse("00000000-0000-0000-0000-000000000005"), "Bolsa", TaxRateType.FixedPerUnit, 0m, false, null),
    ];

    [Fact]
    public void Calculate_RandomDocuments_TotalsAddUp()
    {
        var random = new Random(424242);
        for (var i = 0; i < Iterations; i++)
        {
            var request = RandomRequest(random, allowTinyFixedTaxes: true);
            var result = PricingEngine.Calculate(request);
            var at = $"iteration {i}";

            Assert.Equal(result.Subtotal + result.TaxTotal, result.Total);
            Assert.Equal(result.Total, result.Lines.Sum(line => line.Total));
            Assert.Equal(result.Subtotal, result.Lines.Sum(line => line.Net));
            Assert.Equal(result.TaxTotal, result.Lines.Sum(line => line.TaxAmount));
            Assert.Equal(result.TaxTotal, result.Breakdown.Sum(breakdownEntry => breakdownEntry.TaxAmount));
            Assert.Equal(result.Lines.Sum(line => line.LineDiscount + line.DocumentDiscountShare), result.DiscountTotal);
            Assert.Equal(result.Lines.Sum(line => line.DocumentDiscountShare), result.DocumentDiscountAmount);

            foreach (var line in result.Lines)
            {
                var all = new[] { line.Gross, line.LineDiscount, line.DocumentDiscountShare, line.AmountAfterDiscounts, line.Net, line.TaxAmount, line.Total };
                Assert.All(all, amount => Assert.True(amount >= 0m));
                Assert.Equal(line.Gross - line.LineDiscount - line.DocumentDiscountShare, line.AmountAfterDiscounts);
                Assert.Equal(line.Net + line.TaxAmount, line.Total);
                Assert.Equal(line.TaxAmount, line.Taxes.Sum(tax => tax.Amount));
                Assert.True(Rounded(line.Total, request.MinorUnits));
                Assert.True(Rounded(line.Net, request.MinorUnits));
                Assert.True(Rounded(line.TaxAmount, request.MinorUnits));
            }
        }
    }

    [Fact]
    public void Calculate_PricesIncludingTax_LineTotalIsAmountAfterDiscounts()
    {
        var random = new Random(777);
        var checkedLines = 0;
        for (var i = 0; i < Iterations; i++)
        {
            var request = RandomRequest(random, allowTinyFixedTaxes: false, forceIncluded: true);
            var result = PricingEngine.Calculate(request);
            for (var l = 0; l < result.Lines.Count; l++)
            {
                var fixedTaxes = request.Lines[l].Taxes.Where(tax => tax.Type == TaxRateType.FixedPerUnit).Sum(tax => Rounding.Round(tax.Rate * request.Lines[l].Quantity, request.MinorUnits, request.RoundingMode));
                if (result.Lines[l].AmountAfterDiscounts >= fixedTaxes)
                {
                    Assert.Equal(result.Lines[l].AmountAfterDiscounts, result.Lines[l].Total);
                    checkedLines++;
                }
            }
        }

        Assert.True(checkedLines > Iterations);
    }

    [Fact]
    public void Calculate_PricesExcludingTax_NetIsAmountAfterDiscounts()
    {
        var random = new Random(31337);
        for (var i = 0; i < Iterations; i++)
        {
            var request = RandomRequest(random, allowTinyFixedTaxes: true, forceIncluded: false);
            foreach (var line in PricingEngine.Calculate(request).Lines)
            {
                Assert.Equal(line.AmountAfterDiscounts, line.Net);
            }
        }
    }

    [Fact]
    public void Calculate_WithDocumentDiscount_DistributesItOverDiscountableLines()
    {
        var random = new Random(9001);
        for (var i = 0; i < Iterations; i++)
        {
            var request = RandomRequest(random, allowTinyFixedTaxes: false) with { DocumentDiscount = new DiscountInput(DiscountKind.Percent, random.Next(1, 100)) };
            var result = PricingEngine.Calculate(request);
            var eligible = result.Lines.Where((_, index) => request.Lines[index].Discountable).Sum(line => line.Gross - line.LineDiscount);
            var expected = Rounding.Round(eligible * ((DiscountInput)request.DocumentDiscount!).Value / 100m, request.MinorUnits, request.RoundingMode);
            Assert.Equal(expected, result.DocumentDiscountAmount);

            for (var l = 0; l < result.Lines.Count; l++)
            {
                if (!request.Lines[l].Discountable)
                {
                    Assert.Equal(0m, result.Lines[l].DocumentDiscountShare);
                }

                Assert.True(result.Lines[l].DocumentDiscountShare <= result.Lines[l].Gross - result.Lines[l].LineDiscount);
            }
        }
    }

    [Fact]
    public void Calculate_SameRequestTwice_ReturnsSameResult()
    {
        var random = new Random(5);
        for (var i = 0; i < 200; i++)
        {
            var request = RandomRequest(random, allowTinyFixedTaxes: true);
            var first = PricingEngine.Calculate(request);
            var second = PricingEngine.Calculate(request);
            Assert.Equal(first.Total, second.Total);
            Assert.Equal(first.Lines.Select(line => (line.Net, line.TaxAmount, line.DocumentDiscountShare)), second.Lines.Select(line => (line.Net, line.TaxAmount, line.DocumentDiscountShare)));
        }
    }

    [Fact]
    public void Calculate_WithInvalidInput_Throws()
    {
        var line = new PricingLineInput("a", 10m, 1m, true, null, []);
        Assert.Throws<ArgumentException>(() => PricingEngine.Calculate(new PricingRequest([line with { Quantity = 0m }], null, false, 0, RoundingMode.HalfUp)));
        Assert.Throws<ArgumentException>(() => PricingEngine.Calculate(new PricingRequest([line with { UnitPrice = -1m }], null, false, 0, RoundingMode.HalfUp)));
        Assert.Throws<ArgumentOutOfRangeException>(() => PricingEngine.Calculate(new PricingRequest([line], null, false, 11, RoundingMode.HalfUp)));
        Assert.Throws<ArgumentOutOfRangeException>(() => PricingEngine.Calculate(new PricingRequest([line with { Discount = new DiscountInput(DiscountKind.Percent, 101m) }], null, false, 0, RoundingMode.HalfUp)));
    }

    [Fact]
    public void Calculate_WithDiscountAboveValue_ClampsIt()
    {
        var line = new PricingLineInput("a", 100m, 1m, true, new DiscountInput(DiscountKind.Amount, 500m), []);
        var result = PricingEngine.Calculate(new PricingRequest([line], new DiscountInput(DiscountKind.Amount, 900m), false, 0, RoundingMode.HalfUp));
        Assert.Equal(100m, result.Lines[0].LineDiscount);
        Assert.Equal(0m, result.Lines[0].DocumentDiscountShare);
        Assert.Equal(0m, result.Total);
    }

    private static bool Rounded(decimal value, int minor) => decimal.Round(value, minor) == value;

    private static PricingRequest RandomRequest(Random random, bool allowTinyFixedTaxes, bool? forceIncluded = null)
    {
        var minor = random.Next(3) switch { 0 => 0, 1 => 2, _ => 3 };
        var included = forceIncluded ?? random.Next(2) == 0;
        var lines = new List<PricingLineInput>();
        var count = random.Next(1, 9);
        for (var i = 0; i < count; i++)
        {
            var quantity = random.Next(4) == 0 ? random.Next(1, 30_000) / 1000m : random.Next(1, 15);
            var price = random.Next(1, 2_000_000) / (decimal)Math.Pow(10, minor);
            var taxes = new List<TaxRuleInput>();
            foreach (var rule in Rules)
            {
                if (random.Next(3) != 0)
                {
                    continue;
                }

                taxes.Add(rule.Type == TaxRateType.FixedPerUnit
                    ? rule with { Rate = allowTinyFixedTaxes ? random.Next(1, 500) / (decimal)Math.Pow(10, Math.Max(minor - 1, 0)) : Math.Max(price / 50m, 0m) }
                    : rule);
            }

            var discount = random.Next(4) == 0
                ? new DiscountInput(DiscountKind.Percent, random.Next(1, 100))
                : random.Next(8) == 0 ? new DiscountInput(DiscountKind.Amount, random.Next(1, 500) / (decimal)Math.Pow(10, minor)) : null;
            lines.Add(new PricingLineInput($"l{i}", price, quantity, random.Next(6) != 0, discount, taxes));
        }

        var document = random.Next(3) == 0
            ? (random.Next(2) == 0 ? new DiscountInput(DiscountKind.Percent, random.Next(1, 1000) / 10m) : new DiscountInput(DiscountKind.Amount, random.Next(1, 3000) / (decimal)Math.Pow(10, minor)))
            : null;
        return new PricingRequest(lines, document, included, minor, random.Next(2) == 0 ? RoundingMode.HalfUp : RoundingMode.HalfEven);
    }
}
