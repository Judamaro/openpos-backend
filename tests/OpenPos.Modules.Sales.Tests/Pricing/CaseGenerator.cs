// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Tests.Pricing;

/// <summary>
/// Deterministic generator of the "generated" golden cases (fixed seed, no clock). The expected values come from <see cref="ReferencePricing"/>,
/// never from the engine under test. Regenerate the file with <c>OPENPOS_REGENERATE_GOLDEN=1 dotnet test --project tests/OpenPos.Modules.Sales.Tests</c>.
/// </summary>
public static class CaseGenerator
{
    public const int Seed = 20261127;

    public const int GeneratedCount = 250;

    private static readonly (string Code, int Minor)[] Currencies = [("COP", 0), ("USD", 2), ("KWD", 3)];

    private static readonly CaseTax[] SimpleTaxes =
    [
        new() { Name = "IVA 19%", Rate = "19", FiscalCode = "01" },
        new() { Name = "IVA 5%", Rate = "5", FiscalCode = "01" },
        new() { Name = "INC 8%", Rate = "8", FiscalCode = "04" },
        new() { Name = "Exento 0%", Rate = "0", FiscalCode = "01" },
        new() { Name = "Tasa 7.5%", Rate = "7.5", FiscalCode = "01" },
        new() { Name = "Tasa 12.345%", Rate = "12.345" },
    ];

    public static List<PricingCase> Generate()
    {
        var random = new Random(Seed);
        var cases = new List<PricingCase>(GeneratedCount);
        for (var index = 0; index < GeneratedCount; index++)
        {
            var (currency, minor) = Currencies[index % Currencies.Length];
            var incl = (index / 3) % 2 == 0;
            var mode = random.Next(4) == 0 ? "HALF_EVEN" : "HALF_UP";
            var c = new PricingCase
            {
                Name = $"generated #{index + 1:000} {currency} {(incl ? "incl" : "excl")} {mode}",
                Source = "generated",
                Currency = currency,
                MinorUnits = minor,
                RoundingMode = mode,
                PricesIncludeTax = incl,
            };

            var lineCount = random.Next(1, 7);
            for (var l = 0; l < lineCount; l++)
            {
                c.Lines.Add(RandomLine(random, minor, l, index));
            }

            if (random.Next(3) == 0)
            {
                c.DocumentDiscount = RandomDiscount(random, minor, c.Lines);
            }

            if (random.Next(5) == 0)
            {
                c.CashRoundingIncrement = minor == 0 ? "50" : minor == 2 ? "0.05" : "0.005";
            }

            c.Expected = ReferencePricing.Calculate(c);
            cases.Add(c);
        }

        return cases;
    }

    private static CaseLine RandomLine(Random random, int minor, int lineIndex, int caseIndex)
    {
        // Prices with up to 4 decimals (the money precision), usually at the currency's own precision.
        var scale = random.Next(5) == 0 ? Math.Min(4, minor + 1 + random.Next(2)) : minor;
        var magnitude = random.Next(3) switch { 0 => 100, 1 => 20_000, _ => 3_000_000 };
        var price = random.Next(1, magnitude) / (decimal)Math.Pow(10, scale);
        var quantity = random.Next(4) == 0
            ? (random.Next(1, 20_000) / 1000m).ToString("0.###", CultureInfo.InvariantCulture)
            : random.Next(1, 12).ToString(CultureInfo.InvariantCulture);

        var line = new CaseLine
        {
            Key = $"l{lineIndex + 1}",
            UnitPrice = price.ToString("0.####", CultureInfo.InvariantCulture),
            Quantity = quantity,
            Discountable = random.Next(8) != 0,
        };

        var taxKind = random.Next(10);
        if (taxKind is >= 0 and <= 4)
        {
            line.Taxes.Add(SimpleTaxes[random.Next(SimpleTaxes.Length)]);
        }
        else if (taxKind == 5)
        {
            line.Taxes.Add(SimpleTaxes[0]);
            line.Taxes.Add(SimpleTaxes[2]);
        }
        else if (taxKind == 6)
        {
            line.Taxes.Add(new CaseTax { Name = "ICO 10%", Rate = "10", FiscalCode = "04" });
            line.Taxes.Add(new CaseTax { Name = "Sobretasa 5%", Rate = "5", Compound = true });
        }
        else if (taxKind == 7)
        {
            line.Taxes.Add(SimpleTaxes[0]);
            line.Taxes.Add(new CaseTax { Name = "Bolsa", Type = "FIXED_PER_UNIT", Rate = FixedRate(random, minor) });
        }
        else if (taxKind == 8)
        {
            line.Taxes.Add(SimpleTaxes[1]);
            line.Taxes.Add(new CaseTax { Name = "ICO 3%", Rate = "3" });
            line.Taxes.Add(new CaseTax { Name = "Sobretasa 4%", Rate = "4", Compound = true });
            line.Taxes.Add(new CaseTax { Name = "Impuesto fijo", Type = "FIXED_PER_UNIT", Rate = FixedRate(random, minor) });
        }

        if (line.Discountable && random.Next(3) == 0)
        {
            line.Discount = random.Next(2) == 0
                ? new CaseDiscount { Kind = "PERCENT", Value = (random.Next(1, 3001) / 100m).ToString("0.##", CultureInfo.InvariantCulture) }
                : new CaseDiscount { Kind = "AMOUNT", Value = (random.Next(1, 40) * (decimal)Math.Pow(10, Math.Max(0, 1 - minor)) / (decimal)Math.Pow(10, minor)).ToString("0.####", CultureInfo.InvariantCulture) };
        }

        return line;
    }

    private static string FixedRate(Random random, int minor) =>
        (random.Next(1, 30) * (minor == 0 ? 10m : 1m) / (decimal)Math.Pow(10, minor == 0 ? 0 : minor)).ToString("0.####", CultureInfo.InvariantCulture);

    private static CaseDiscount RandomDiscount(Random random, int minor, List<CaseLine> lines)
    {
        if (random.Next(2) == 0)
        {
            return new CaseDiscount { Kind = "PERCENT", Value = (random.Next(1, 4001) / 100m).ToString("0.##", CultureInfo.InvariantCulture) };
        }

        // An amount: about a tenth of the first line, at the currency's precision (the engine clamps anything above the eligible total).
        var first = decimal.Parse(lines[0].UnitPrice, CultureInfo.InvariantCulture) * decimal.Parse(lines[0].Quantity, CultureInfo.InvariantCulture);
        var amount = Math.Max(1m / (decimal)Math.Pow(10, minor), decimal.Round(first / 10m * (random.Next(1, 20) / 10m), minor));
        return new CaseDiscount { Kind = "AMOUNT", Value = amount.ToString("0.####", CultureInfo.InvariantCulture) };
    }

    public static PricingCaseFile BuildFile()
    {
        var file = new PricingCaseFile { EngineVersion = 1 };
        file.Cases.AddRange(HandwrittenCases.All());
        file.Cases.AddRange(Generate());
        return file;
    }
}
