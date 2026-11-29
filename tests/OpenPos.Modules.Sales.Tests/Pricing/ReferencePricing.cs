// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Tests.Pricing;

/// <summary>
/// The straightforward reference implementation behind the generated golden cases. It shares no code with the engine under test: it works with
/// exact fractions, follows the algorithm of POS-04 step by step (rounding only where the spec rounds) and solves the "prices include tax" base
/// by evaluating the running subtotal as a linear function of the unknown base.
/// </summary>
public static class ReferencePricing
{
    public static CaseExpected Calculate(PricingCase c)
    {
        var halfEven = c.RoundingMode == "HALF_EVEN";
        var minor = c.MinorUnits;
        Rational R(Rational value) => value.Round(minor, halfEven);

        var n = c.Lines.Count;
        var gross = new Rational[n];
        var lineDiscount = new Rational[n];
        var afterLine = new Rational[n];
        for (var i = 0; i < n; i++)
        {
            var line = c.Lines[i];
            gross[i] = R(Rational.Parse(line.UnitPrice) * Rational.Parse(line.Quantity));
            lineDiscount[i] = line.Discount is null ? Rational.Zero : Rational.Min(DiscountOf(line.Discount, gross[i], R), gross[i]);
            afterLine[i] = gross[i] - lineDiscount[i];
        }

        var share = Prorate(c, afterLine, R);
        var expected = new CaseExpected();
        var groups = new List<(string Name, string Type, string Rate, string? Code, Rational Base, Rational Amount)>();
        Rational subtotal = Rational.Zero, taxTotal = Rational.Zero, discountTotal = Rational.Zero;

        for (var i = 0; i < n; i++)
        {
            var line = c.Lines[i];
            var amount = afterLine[i] - share[i];
            var qty = Rational.Parse(line.Quantity);
            Rational net;
            var taxes = new List<(CaseTax Rule, Rational Base, Rational Amount)>();

            if (!c.PricesIncludeTax)
            {
                net = amount;
                var previous = Rational.Zero;
                foreach (var rule in line.Taxes)
                {
                    var rate = Rational.Parse(rule.Rate);
                    Rational taxBase;
                    Rational tax;
                    if (rule.Type == "FIXED_PER_UNIT")
                    {
                        taxBase = amount;
                        tax = R(rate * qty);
                    }
                    else
                    {
                        taxBase = rule.Compound ? amount + previous : amount;
                        tax = R(taxBase * rate / Rational.From(100m));
                    }

                    taxes.Add((rule, taxBase, tax));
                    previous += tax;
                }
            }
            else
            {
                // The running subtotal S (base + taxes so far) as alpha x base + beta.
                Rational alpha = Rational.One, beta = Rational.Zero;
                var partial = new List<(Rational Alpha, Rational Beta)>();
                foreach (var rule in line.Taxes)
                {
                    var rate = Rational.Parse(rule.Rate);
                    if (rule.Type == "FIXED_PER_UNIT")
                    {
                        beta += R(rate * qty);
                    }
                    else if (rule.Compound)
                    {
                        var factor = Rational.One + (rate / Rational.From(100m));
                        alpha *= factor;
                        beta *= factor;
                    }
                    else
                    {
                        alpha += rate / Rational.From(100m);
                    }

                    partial.Add((alpha, beta));
                }

                var exactBase = Rational.Max(Rational.Zero, (amount - beta) / alpha);
                var previousSubtotal = exactBase;
                var roundedSum = Rational.Zero;
                var amounts = new List<Rational>();
                foreach (var (a, b) in partial)
                {
                    var subtotalAtThisTax = (a * exactBase) + b;
                    amounts.Add(R(subtotalAtThisTax - previousSubtotal));
                    previousSubtotal = subtotalAtThisTax;
                    roundedSum += amounts[^1];
                }

                net = Rational.Max(Rational.Zero, amount - roundedSum);
                var running = Rational.Zero;
                for (var t = 0; t < line.Taxes.Count; t++)
                {
                    var rule = line.Taxes[t];
                    var taxBase = rule.Type == "PERCENT" && rule.Compound ? net + running : net;
                    taxes.Add((rule, taxBase, amounts[t]));
                    running += amounts[t];
                }
            }

            var lineTax = taxes.Aggregate(Rational.Zero, (sum, t) => sum + t.Amount);
            expected.Lines.Add(new ExpectedLine
            {
                Key = line.Key,
                Gross = Text(gross[i], minor),
                LineDiscount = Text(lineDiscount[i], minor),
                DocumentDiscountShare = Text(share[i], minor),
                Net = Text(net, minor),
                Tax = Text(lineTax, minor),
                Total = Text(net + lineTax, minor),
                Taxes = [.. taxes.Select(tax => new ExpectedTax { Name = tax.Rule.Name, Base = Text(tax.Base, minor), Amount = Text(tax.Amount, minor) })],
            });

            subtotal += net;
            taxTotal += lineTax;
            discountTotal += lineDiscount[i] + share[i];
            foreach (var (rule, taxBase, taxAmount) in taxes)
            {
                var index = groups.FindIndex(group => group.Name == rule.Name && group.Type == rule.Type && Rational.Parse(group.Rate) == Rational.Parse(rule.Rate) && group.Code == rule.FiscalCode);
                if (index < 0)
                {
                    groups.Add((rule.Name, rule.Type, rule.Rate, rule.FiscalCode, taxBase, taxAmount));
                }
                else
                {
                    var g = groups[index];
                    groups[index] = (g.Name, g.Type, g.Rate, g.Code, g.Base + taxBase, g.Amount + taxAmount);
                }
            }
        }

        expected.Subtotal = Text(subtotal, minor);
        expected.TaxTotal = Text(taxTotal, minor);
        expected.DiscountTotal = Text(discountTotal, minor);
        expected.Total = Text(subtotal + taxTotal, minor);
        expected.Breakdown = [.. groups.Select(group => new ExpectedBreakdown { Name = group.Name, Type = group.Type, Rate = group.Rate, FiscalCode = group.Code, TaxableBase = Text(group.Base, minor), TaxAmount = Text(group.Amount, minor) })];

        if (c.CashRoundingIncrement is { } incrementText)
        {
            var total = subtotal + taxTotal;
            var increment = Rational.Parse(incrementText);
            // round(total / increment) to an integer, then back: the same midpoint rule as every other rounding.
            var rounded = (total / increment).Round(0, halfEven) * increment;
            expected.CashRoundingAdjustment = Text(rounded - total, minor);
        }

        return expected;
    }

    private static Rational DiscountOf(CaseDiscount discount, Rational basis, Func<Rational, Rational> round) =>
        discount.Kind == "PERCENT"
            ? round(basis * Rational.Parse(discount.Value) / Rational.From(100m))
            : round(Rational.Parse(discount.Value));

    private static Rational[] Prorate(PricingCase c, Rational[] afterLine, Func<Rational, Rational> round)
    {
        var shares = new Rational[afterLine.Length];
        if (c.DocumentDiscount is null)
        {
            return shares;
        }

        var eligible = Enumerable.Range(0, afterLine.Length).Where(index => c.Lines[index].Discountable && afterLine[index] > Rational.Zero).ToList();
        var weight = eligible.Aggregate(Rational.Zero, (sum, i) => sum + afterLine[i]);
        if (eligible.Count == 0)
        {
            return shares;
        }

        var discount = Rational.Min(DiscountOf(c.DocumentDiscount, weight, round), weight);
        if (discount <= Rational.Zero)
        {
            return shares;
        }

        foreach (var i in eligible)
        {
            shares[i] = round(discount * afterLine[i] / weight);
        }

        var residue = discount - eligible.Aggregate(Rational.Zero, (sum, i) => sum + shares[i]);
        var ranked = eligible.OrderByDescending(index => afterLine[index], Comparer<Rational>.Create((left, right) => left.CompareTo(right))).ThenBy(index => index).ToList();
        var unit = Rational.One / Rational.From((decimal)Math.Pow(10, c.MinorUnits));
        // The residue is a whole number of minor units; hand it out one unit at a time to the largest line that can take it.
        var steps = (residue / unit).Round(0, halfEven: false);
        var direction = residue > Rational.Zero ? Rational.One : -Rational.One;
        var count = (int)BigIntegerAbs(steps);
        for (var k = 0; k < count; k++)
        {
            foreach (var i in ranked)
            {
                var next = shares[i] + (direction * unit);
                if (next >= Rational.Zero && next <= afterLine[i])
                {
                    shares[i] = next;
                    break;
                }
            }
        }

        return shares;
    }

    private static System.Numerics.BigInteger BigIntegerAbs(Rational value) => System.Numerics.BigInteger.Abs(value.Numerator / value.Denominator);

    private static string Text(Rational value, int minor) => value.ToDecimal().ToString("F" + minor.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
}
