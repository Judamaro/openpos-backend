// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain.Pricing;

/// <summary>
/// The totals engine of POS-04: pure, deterministic, decimal only. The sale stores <see cref="EngineVersion"/>; a change of the algorithm
/// raises it and never recalculates closed sales (POS-04 RN-3).
/// </summary>
/// <remarks>
/// Order of operations per line: <c>gross = round(unit_price x quantity)</c>; line discount (PERCENT rounded, AMOUNT as given, both clamped
/// to the gross); document discount prorated over the discountable lines in proportion to their amount after the line discount (shares
/// rounded, residue on the largest line); then the taxes on <c>gross - line discount - share</c>.
/// <list type="bullet">
/// <item>Prices excluding tax: base = amount; simple percentages on the base, compound ones on <c>base + the already rounded previous taxes</c>, fixed taxes <c>rate x quantity</c>; every tax rounded.</item>
/// <item>Prices including tax: the base is solved backwards from the algebraic form (every tax is <c>a x base + c</c>), which equals dividing by <c>1 + sum of simple rates</c> after removing the fixed taxes and un-compounding in reverse order; every tax is rounded and the base is
/// <c>amount - sum of rounded taxes</c>, so the line adds up to the displayed price. When the amount is smaller than the fixed taxes the base is 0 and the line costs the fixed taxes: a discount never reduces a fixed tax (POS-03 RN-3).</item>
/// </list>
/// Rounding happens per line and per tax (UBL 2.1), never on the document.
/// </remarks>
public static class PricingEngine
{
    /// <summary>Version of the algorithm, stored in <c>sales.engine_version</c>.</summary>
    public const int EngineVersion = 1;

    /// <summary>Prices a document: line and document discounts, taxes in the requested mode, rounding per line and per tax, and the totals.</summary>
    /// <param name="request">The request.</param>
    /// <returns>The priced lines and the totals of the document.</returns>
    public static PricingResult Calculate(PricingRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.MinorUnits is < 0 or > 10)
        {
            throw new ArgumentOutOfRangeException(nameof(request), "minor units must be between 0 and 10");
        }

        var minor = request.MinorUnits;
        var mode = request.RoundingMode;
        var lines = request.Lines;

        var gross = new decimal[lines.Count];
        var lineDiscount = new decimal[lines.Count];
        var afterLine = new decimal[lines.Count];
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (line.UnitPrice < 0 || line.Quantity <= 0)
            {
                throw new ArgumentException($"line '{line.LineKey}': unit price must not be negative and quantity must be positive", nameof(request));
            }

            gross[i] = Rounding.Round(line.UnitPrice * line.Quantity, minor, mode);
            lineDiscount[i] = line.Discount is null ? 0m : Math.Min(DiscountAmount(line.Discount, gross[i], minor, mode), gross[i]);
            afterLine[i] = gross[i] - lineDiscount[i];
        }

        var shares = ProrateDocumentDiscount(request, afterLine, minor, mode);

        var priced = new PricedLine[lines.Count];
        for (var i = 0; i < lines.Count; i++)
        {
            var amount = afterLine[i] - shares[i];
            priced[i] = request.PricesIncludeTax
                ? PriceIncludingTax(lines[i], gross[i], lineDiscount[i], shares[i], amount, minor, mode)
                : PriceExcludingTax(lines[i], gross[i], lineDiscount[i], shares[i], amount, minor, mode);
        }

        return Totals(priced);
    }

    /// <summary>Amount of a discount over <paramref name="basis"/>: a percentage is rounded to the minor unit, an amount is rounded as well.</summary>
    internal static decimal DiscountAmount(DiscountInput discount, decimal basis, int minor, RoundingMode mode)
    {
        switch (discount.Kind)
        {
            case DiscountKind.Percent:
                if (discount.Value is < 0 or > 100)
                {
                    throw new ArgumentOutOfRangeException(nameof(discount), "a percentage must be between 0 and 100");
                }

                return Rounding.Round(basis * discount.Value / 100m, minor, mode);
            case DiscountKind.Amount:
                if (discount.Value < 0)
                {
                    throw new ArgumentOutOfRangeException(nameof(discount), "a discount amount must not be negative");
                }

                return Rounding.Round(discount.Value, minor, mode);
            default:
                throw new ArgumentOutOfRangeException(nameof(discount));
        }
    }

    private static decimal[] ProrateDocumentDiscount(PricingRequest request, decimal[] afterLine, int minor, RoundingMode mode)
    {
        var shares = new decimal[afterLine.Length];
        if (request.DocumentDiscount is null)
        {
            return shares;
        }

        var eligible = new List<int>();
        var weight = 0m;
        for (var i = 0; i < afterLine.Length; i++)
        {
            if (request.Lines[i].Discountable && afterLine[i] > 0)
            {
                eligible.Add(i);
                weight += afterLine[i];
            }
        }

        if (eligible.Count == 0)
        {
            return shares;
        }

        var discount = Math.Min(DiscountAmount(request.DocumentDiscount, weight, minor, mode), weight);
        if (discount <= 0)
        {
            return shares;
        }

        var distributed = 0m;
        foreach (var i in eligible)
        {
            shares[i] = Rounding.Round(discount * afterLine[i] / weight, minor, mode);
            distributed += shares[i];
        }

        // The residue (positive or negative, a few minor units) goes to the line with the largest amount (first one on ties), spilling to the
        // next largest only if the largest cannot take it (a share never exceeds the line nor goes negative).
        var residue = discount - distributed;
        if (residue != 0)
        {
            var step = residue > 0 ? 1 : -1;
            var remaining = Math.Abs(residue);
            foreach (var i in eligible.OrderByDescending(candidate => afterLine[candidate]).ThenBy(candidate => candidate))
            {
                var capacity = step > 0 ? afterLine[i] - shares[i] : shares[i];
                var take = Math.Min(remaining, capacity);
                shares[i] += step * take;
                remaining -= take;
                if (remaining == 0)
                {
                    break;
                }
            }
        }

        return shares;
    }

    private static PricedLine PriceExcludingTax(PricingLineInput line, decimal gross, decimal lineDiscount, decimal share, decimal amount, int minor, RoundingMode mode)
    {
        var taxes = new List<LineTaxResult>(line.Taxes.Count);
        var previous = 0m;
        foreach (var rule in line.Taxes)
        {
            decimal taxBase;
            decimal tax;
            switch (rule.Type)
            {
                case TaxRateType.FixedPerUnit:
                    taxBase = amount;
                    tax = Rounding.Round(rule.Rate * line.Quantity, minor, mode);
                    break;
                default:
                    taxBase = rule.IsCompound ? amount + previous : amount;
                    tax = Rounding.Round(taxBase * rule.Rate / 100m, minor, mode);
                    break;
            }

            taxes.Add(new LineTaxResult(rule, taxBase, tax));
            previous += tax;
        }

        return new PricedLine(line.LineKey, gross, lineDiscount, share, amount, amount, previous, amount + previous, taxes);
    }

    private static PricedLine PriceIncludingTax(PricingLineInput line, decimal gross, decimal lineDiscount, decimal share, decimal amount, int minor, RoundingMode mode)
    {
        // Every tax is linear in the base: amount_i = a_i x base + c_i.
        var slopes = new decimal[line.Taxes.Count];
        var constants = new decimal[line.Taxes.Count];
        decimal slopeSum = 0, constantSum = 0;
        for (var i = 0; i < line.Taxes.Count; i++)
        {
            var rule = line.Taxes[i];
            if (rule.Type == TaxRateType.FixedPerUnit)
            {
                constants[i] = Rounding.Round(rule.Rate * line.Quantity, minor, mode);
            }
            else if (rule.IsCompound)
            {
                slopes[i] = rule.Rate / 100m * (1m + slopeSum);
                constants[i] = rule.Rate / 100m * constantSum;
            }
            else
            {
                slopes[i] = rule.Rate / 100m;
            }

            slopeSum += slopes[i];
            constantSum += constants[i];
        }

        var numerator = Math.Max(0m, amount - constantSum);
        var denominator = 1m + slopeSum;
        var taxes = new List<LineTaxResult>(line.Taxes.Count);
        var roundedSum = 0m;
        var amounts = new decimal[line.Taxes.Count];
        for (var i = 0; i < line.Taxes.Count; i++)
        {
            // slope x numerator first, one division last: a result that is exactly a midpoint is never turned into 0.4999...
            amounts[i] = Rounding.Round((slopes[i] * numerator / denominator) + constants[i], minor, mode);
            roundedSum += amounts[i];
        }

        var net = Math.Max(0m, amount - roundedSum);
        var previous = 0m;
        for (var i = 0; i < line.Taxes.Count; i++)
        {
            var rule = line.Taxes[i];
            var taxBase = rule.Type == TaxRateType.Percent && rule.IsCompound ? net + previous : net;
            taxes.Add(new LineTaxResult(rule, taxBase, amounts[i]));
            previous += amounts[i];
        }

        return new PricedLine(line.LineKey, gross, lineDiscount, share, amount, net, roundedSum, net + roundedSum, taxes);
    }

    private static PricingResult Totals(PricedLine[] lines)
    {
        var subtotal = lines.Sum(line => line.Net);
        var tax = lines.Sum(line => line.TaxAmount);
        var discount = lines.Sum(line => line.LineDiscount + line.DocumentDiscountShare);
        var documentDiscount = lines.Sum(line => line.DocumentDiscountShare);
        return new PricingResult(EngineVersion, lines, subtotal, discount, documentDiscount, tax, subtotal + tax, TaxBreakdown.Build(lines.SelectMany(line => line.Taxes)));
    }
}

/// <summary>Groups the taxes of the lines by rate for the document and the Z report.</summary>
public static class TaxBreakdown
{
    /// <summary>Groups the taxes by name, kind, rate and fiscal code, in order of first appearance, adding up bases and amounts.</summary>
    /// <param name="taxes">The taxes.</param>
    /// <returns>One entry per distinct tax rate.</returns>
    public static IReadOnlyList<TaxBreakdownEntry> Build(IEnumerable<LineTaxResult> taxes)
    {
        var groups = new Dictionary<(string Name, TaxRateType Type, decimal Rate, string? Code), (Guid RateId, decimal Base, decimal Amount)>();
        var order = new List<(string, TaxRateType, decimal, string?)>();
        foreach (var tax in taxes)
        {
            var key = (tax.Rule.Name, tax.Rule.Type, tax.Rule.Rate, tax.Rule.FiscalCode);
            if (groups.TryGetValue(key, out var existing))
            {
                groups[key] = (existing.RateId, existing.Base + tax.Base, existing.Amount + tax.Amount);
            }
            else
            {
                groups[key] = (tax.Rule.RateId, tax.Base, tax.Amount);
                order.Add(key);
            }
        }

        return [.. order.Select(key => new TaxBreakdownEntry(groups[key].RateId, key.Item1, key.Item2, key.Item3, key.Item4, groups[key].Base, groups[key].Amount))];
    }
}
