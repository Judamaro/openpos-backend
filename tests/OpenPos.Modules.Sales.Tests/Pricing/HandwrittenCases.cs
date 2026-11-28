// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Modules.Sales.Tests.Pricing;

/// <summary>
/// The golden cases written by hand from the spec (TDD POS-03/POS-04 and the arithmetic of each rule). Their expected values were worked out on
/// paper and are copied verbatim into <c>pricing-cases.json</c>; the reference implementation must agree with them too.
/// </summary>
public static class HandwrittenCases
{
    private static CaseTax Iva19 => new() { Name = "IVA 19%", Rate = "19", FiscalCode = "01" };

    private static CaseTax Iva5 => new() { Name = "IVA 5%", Rate = "5", FiscalCode = "01" };

    private static CaseTax Inc8 => new() { Name = "INC 8%", Rate = "8", FiscalCode = "04" };

    private static CaseLine Line(string key, string price, string qty = "1", bool discountable = true, CaseDiscount? discount = null, params CaseTax[] taxes) =>
        new() { Key = key, UnitPrice = price, Quantity = qty, Discountable = discountable, Discount = discount, Taxes = [.. taxes] };

    private static CaseDiscount Percent(string value) => new() { Kind = "PERCENT", Value = value };

    private static CaseDiscount Amount(string value) => new() { Kind = "AMOUNT", Value = value };

    private static ExpectedLine L(string key, string gross, string lineDiscount, string share, string net, string tax, string total, params (string Name, string Base, string Amount)[] taxes) =>
        new()
        {
            Key = key,
            Gross = gross,
            LineDiscount = lineDiscount,
            DocumentDiscountShare = share,
            Net = net,
            Tax = tax,
            Total = total,
            Taxes = [.. taxes.Select(tax => new ExpectedTax { Name = tax.Name, Base = tax.Base, Amount = tax.Amount })],
        };

    private static CaseExpected E(string subtotal, string discount, string tax, string total, string? cashAdjustment = null, ExpectedBreakdown[]? breakdown = null, params ExpectedLine[] lines) =>
        new() { Subtotal = subtotal, DiscountTotal = discount, TaxTotal = tax, Total = total, CashRoundingAdjustment = cashAdjustment, Breakdown = [.. breakdown ?? []], Lines = [.. lines] };

    private static ExpectedBreakdown B(string name, string rate, string? code, string taxableBase, string amount, string type = "PERCENT") =>
        new() { Name = name, Type = type, Rate = rate, FiscalCode = code, TaxableBase = taxableBase, TaxAmount = amount };

    private static PricingCase Case(string name, string currency, int minor, string mode, bool incl, CaseExpected expected, CaseDiscount? doc = null, string? cash = null, params CaseLine[] lines) =>
        new()
        {
            Name = name,
            Source = "tdd",
            Currency = currency,
            MinorUnits = minor,
            RoundingMode = mode,
            PricesIncludeTax = incl,
            DocumentDiscount = doc,
            CashRoundingIncrement = cash,
            Lines = [.. lines],
            Expected = expected,
        };

    public static IReadOnlyList<PricingCase> All() =>
    [
        Case("tdd: precio con IVA incluido, 11900 COP -> base 10000, IVA 1900", "COP", 0, "HALF_UP", true,
            E("10000", "0", "1900", "11900", null, [B("IVA 19%", "19", "01", "10000", "1900")], L("a", "11900", "0", "0", "10000", "1900", "11900", ("IVA 19%", "10000", "1900"))),
            null, null, Line("a", "11900", "1", true, null, Iva19)),

        Case("tdd: precio neto, 3 x 0.99 USD con IVA 19% -> 2.97 / 0.56 / 3.53", "USD", 2, "HALF_UP", false,
            E("2.97", "0", "0.56", "3.53", null, [B("IVA 19%", "19", "01", "2.97", "0.56")], L("a", "2.97", "0", "0", "2.97", "0.56", "3.53", ("IVA 19%", "2.97", "0.56"))),
            null, null, Line("a", "0.99", "3", true, null, Iva19)),

        Case("tdd: redondeo de efectivo, total 11930 con incremento 50 -> +20", "COP", 0, "HALF_UP", false,
            E("11930", "0", "0", "11930", "20", null, L("a", "11930", "0", "0", "11930", "0", "11930")),
            null, "50", Line("a", "11930")),

        Case("cash rounding: 11920 with increment 50 -> -20", "COP", 0, "HALF_UP", false,
            E("11920", "0", "0", "11920", "-20", null, L("a", "11920", "0", "0", "11920", "0", "11920")),
            null, "50", Line("a", "11920")),

        Case("cash rounding: midpoint 11925 HALF_UP -> +25", "COP", 0, "HALF_UP", false,
            E("11925", "0", "0", "11925", "25", null, L("a", "11925", "0", "0", "11925", "0", "11925")),
            null, "50", Line("a", "11925")),

        Case("cash rounding: midpoint 11925 HALF_EVEN -> -25 (238 is even)", "COP", 0, "HALF_EVEN", false,
            E("11925", "0", "0", "11925", "-25", null, L("a", "11925", "0", "0", "11925", "0", "11925")),
            null, "50", Line("a", "11925")),

        Case("cash rounding: an exact multiple adds nothing", "COP", 0, "HALF_UP", false,
            E("12000", "0", "0", "12000", "0", null, L("a", "12000", "0", "0", "12000", "0", "12000")),
            null, "50", Line("a", "12000")),

        Case("tdd: prorrateo 6000 y 4000 con descuento 1000 -> 600 y 400", "COP", 0, "HALF_UP", false,
            E("9000", "1000", "0", "9000", null, null, L("a", "6000", "0", "600", "5400", "0", "5400"), L("b", "4000", "0", "400", "3600", "0", "3600")),
            Amount("1000"), null, Line("a", "6000"), Line("b", "4000")),

        Case("tdd: tres lineas iguales con 100 COP -> 34, 33, 33", "COP", 0, "HALF_UP", false,
            E("2900", "100", "0", "2900", null, null, L("a", "1000", "0", "34", "966", "0", "966"), L("b", "1000", "0", "33", "967", "0", "967"), L("c", "1000", "0", "33", "967", "0", "967")),
            Amount("100"), null, Line("a", "1000"), Line("b", "1000"), Line("c", "1000")),

        Case("residue is negative: 10/10/10 with 5 -> 1, 2, 2", "COP", 0, "HALF_UP", false,
            E("25", "5", "0", "25", null, null, L("a", "10", "0", "1", "9", "0", "9"), L("b", "10", "0", "2", "8", "0", "8"), L("c", "10", "0", "2", "8", "0", "8")),
            Amount("5"), null, Line("a", "10"), Line("b", "10"), Line("c", "10")),

        Case("KWD (3 decimals): 2.500 + 5% = 0.125", "KWD", 3, "HALF_UP", false,
            E("2.500", "0", "0.125", "2.625", null, null, L("a", "2.500", "0", "0", "2.500", "0.125", "2.625")),
            null, null, Line("a", "2.500", "1", true, null, Iva5)),

        Case("KWD included: 10.500 with 5% -> 10.000 + 0.500", "KWD", 3, "HALF_UP", true,
            E("10.000", "0", "0.500", "10.500", null, null, L("a", "10.500", "0", "0", "10.000", "0.500", "10.500")),
            null, null, Line("a", "10.500", "1", true, null, Iva5)),

        Case("KWD: 3 x 1.250 at 5%, 0.1875 rounds to 0.188 (HALF_UP)", "KWD", 3, "HALF_UP", false,
            E("3.750", "0", "0.188", "3.938", null, null, L("a", "3.750", "0", "0", "3.750", "0.188", "3.938")),
            null, null, Line("a", "1.250", "3", true, null, Iva5)),

        Case("KWD HALF_EVEN midpoint: 0.1865 -> 0.186", "KWD", 3, "HALF_EVEN", false,
            E("3.730", "0", "0.186", "3.916", null, null, L("a", "3.730", "0", "0", "3.730", "0.186", "3.916")),
            null, null, Line("a", "3.730", "1", true, null, Iva5)),

        Case("KWD HALF_UP midpoint: 0.1865 -> 0.187", "KWD", 3, "HALF_UP", false,
            E("3.730", "0", "0.187", "3.917", null, null, L("a", "3.730", "0", "0", "3.730", "0.187", "3.917")),
            null, null, Line("a", "3.730", "1", true, null, Iva5)),

        Case("compound excluded: 10% then 5% on base + previous -> 100 and 55", "COP", 0, "HALF_UP", false,
            E("1000", "0", "155", "1155", null, [B("ICO 10%", "10", null, "1000", "100"), B("Sobretasa 5%", "5", null, "1100", "55")],
                L("a", "1000", "0", "0", "1000", "155", "1155", ("ICO 10%", "1000", "100"), ("Sobretasa 5%", "1100", "55"))),
            null, null, Line("a", "1000", "1", true, null, new CaseTax { Name = "ICO 10%", Rate = "10" }, new CaseTax { Name = "Sobretasa 5%", Rate = "5", Compound = true })),

        Case("compound included: 1155 -> base 1000 (divided in reverse order)", "COP", 0, "HALF_UP", true,
            E("1000", "0", "155", "1155", null, [B("ICO 10%", "10", null, "1000", "100"), B("Sobretasa 5%", "5", null, "1100", "55")],
                L("a", "1155", "0", "0", "1000", "155", "1155", ("ICO 10%", "1000", "100"), ("Sobretasa 5%", "1100", "55"))),
            null, null, Line("a", "1155", "1", true, null, new CaseTax { Name = "ICO 10%", Rate = "10" }, new CaseTax { Name = "Sobretasa 5%", Rate = "5", Compound = true })),

        Case("fixed per unit excluded: 3 x 1000, IVA 19% and 50 per unit", "COP", 0, "HALF_UP", false,
            E("3000", "0", "720", "3720", null, null, L("a", "3000", "0", "0", "3000", "720", "3720", ("IVA 19%", "3000", "570"), ("Bolsa", "3000", "150"))),
            null, null, Line("a", "1000", "3", true, null, Iva19, new CaseTax { Name = "Bolsa", Type = "FIXED_PER_UNIT", Rate = "50" })),

        Case("fixed per unit included: 3720 -> (3720 - 150) / 1.19 = 3000", "COP", 0, "HALF_UP", true,
            E("3000", "0", "720", "3720", null, null, L("a", "3720", "0", "0", "3000", "720", "3720", ("IVA 19%", "3000", "570"), ("Bolsa", "3000", "150"))),
            null, null, Line("a", "1240", "3", true, null, Iva19, new CaseTax { Name = "Bolsa", Type = "FIXED_PER_UNIT", Rate = "50" })),

        Case("mixed excluded: IVA 19%, INC 8% and a fixed 100 per unit on 2 x 2000", "COP", 0, "HALF_UP", false,
            E("4000", "0", "1280", "5280", null, null, L("a", "4000", "0", "0", "4000", "1280", "5280", ("IVA 19%", "4000", "760"), ("INC 8%", "4000", "320"), ("Impuesto fijo", "4000", "200"))),
            null, null, Line("a", "2000", "2", true, null, Iva19, Inc8, new CaseTax { Name = "Impuesto fijo", Type = "FIXED_PER_UNIT", Rate = "100" })),

        Case("mixed included: 5280 -> (5280 - 200) / 1.27 = 4000", "COP", 0, "HALF_UP", true,
            E("4000", "0", "1280", "5280", null, null, L("a", "5280", "0", "0", "4000", "1280", "5280", ("IVA 19%", "4000", "760"), ("INC 8%", "4000", "320"), ("Impuesto fijo", "4000", "200"))),
            null, null, Line("a", "2640", "2", true, null, Iva19, Inc8, new CaseTax { Name = "Impuesto fijo", Type = "FIXED_PER_UNIT", Rate = "100" })),

        Case("HALF_UP midpoint: 0.50 USD at 5% -> 0.03", "USD", 2, "HALF_UP", false,
            E("0.50", "0", "0.03", "0.53", null, null, L("a", "0.50", "0", "0", "0.50", "0.03", "0.53")),
            null, null, Line("a", "0.50", "1", true, null, Iva5)),

        Case("HALF_EVEN midpoint: 0.50 USD at 5% -> 0.02", "USD", 2, "HALF_EVEN", false,
            E("0.50", "0", "0.02", "0.52", null, null, L("a", "0.50", "0", "0", "0.50", "0.02", "0.52")),
            null, null, Line("a", "0.50", "1", true, null, Iva5)),

        Case("HALF_EVEN midpoint to an odd neighbour: 0.70 USD at 5% -> 0.04", "USD", 2, "HALF_EVEN", false,
            E("0.70", "0", "0.04", "0.74", null, null, L("a", "0.70", "0", "0", "0.70", "0.04", "0.74")),
            null, null, Line("a", "0.70", "1", true, null, Iva5)),

        Case("gross midpoint HALF_UP: 0.5 x 5 COP = 2.5 -> 3", "COP", 0, "HALF_UP", false,
            E("3", "0", "0", "3", null, null, L("a", "3", "0", "0", "3", "0", "3")),
            null, null, Line("a", "5", "0.5")),

        Case("gross midpoint HALF_EVEN: 0.5 x 5 COP = 2.5 -> 2", "COP", 0, "HALF_EVEN", false,
            E("2", "0", "0", "2", null, null, L("a", "2", "0", "0", "2", "0", "2")),
            null, null, Line("a", "5", "0.5")),

        Case("weight: 0.355 kg x 2999 = 1064.645 -> 1065", "COP", 0, "HALF_UP", false,
            E("1065", "0", "0", "1065", null, null, L("a", "1065", "0", "0", "1065", "0", "1065")),
            null, null, Line("a", "2999", "0.355")),

        Case("tdd: 10% on a line of 10000 -> base 9000, IVA on the discounted base", "COP", 0, "HALF_UP", false,
            E("9000", "1000", "1710", "10710", null, null, L("a", "10000", "1000", "0", "9000", "1710", "10710", ("IVA 19%", "9000", "1710"))),
            null, null, Line("a", "10000", "1", true, Percent("10"), Iva19)),

        Case("line discount by amount 2500 over 10000", "COP", 0, "HALF_UP", false,
            E("7500", "2500", "1425", "8925", null, null, L("a", "10000", "2500", "0", "7500", "1425", "8925")),
            null, null, Line("a", "10000", "1", true, Amount("2500"), Iva19)),

        Case("tax included and line discount 10%: 11900 -> 10710 = 9000 + 1710", "COP", 0, "HALF_UP", true,
            E("9000", "1190", "1710", "10710", null, null, L("a", "11900", "1190", "0", "9000", "1710", "10710")),
            null, null, Line("a", "11900", "1", true, Percent("10"), Iva19)),

        Case("tax included and document discount 10%", "COP", 0, "HALF_UP", true,
            E("9000", "1190", "1710", "10710", null, null, L("a", "11900", "0", "1190", "9000", "1710", "10710")),
            Percent("10"), null, Line("a", "11900", "1", true, null, Iva19)),

        Case("no_discount line is left out of the proration (amount 1000)", "COP", 0, "HALF_UP", false,
            E("9000", "1000", "0", "9000", null, null, L("a", "6000", "0", "1000", "5000", "0", "5000"), L("b", "4000", "0", "0", "4000", "0", "4000")),
            Amount("1000"), null, Line("a", "6000"), Line("b", "4000", "1", false)),

        Case("no_discount line is left out of the proration (10% of the discountable 6000)", "COP", 0, "HALF_UP", false,
            E("9400", "600", "0", "9400", null, null, L("a", "6000", "0", "600", "5400", "0", "5400"), L("b", "4000", "0", "0", "4000", "0", "4000")),
            Percent("10"), null, Line("a", "6000"), Line("b", "4000", "1", false)),

        Case("fixed tax is never reduced by a discount (included, 50%)", "COP", 0, "HALF_UP", true,
            E("400", "500", "100", "500", null, null, L("a", "1000", "500", "0", "400", "100", "500", ("Bolsa", "400", "100"))),
            null, null, Line("a", "1000", "1", true, Percent("50"), new CaseTax { Name = "Bolsa", Type = "FIXED_PER_UNIT", Rate = "100" })),

        Case("fixed tax is never reduced by a discount (100% leaves the fixed tax)", "COP", 0, "HALF_UP", false,
            E("0", "1000", "100", "100", null, null, L("a", "1000", "1000", "0", "0", "100", "100", ("Bolsa", "0", "100"))),
            null, null, Line("a", "1000", "1", true, Percent("100"), new CaseTax { Name = "Bolsa", Type = "FIXED_PER_UNIT", Rate = "100" })),

        Case("fixed tax with included prices and a 100% discount", "COP", 0, "HALF_UP", true,
            E("0", "1000", "100", "100", null, null, L("a", "1000", "1000", "0", "0", "100", "100", ("Bolsa", "0", "100"))),
            null, null, Line("a", "1000", "1", true, Percent("100"), new CaseTax { Name = "Bolsa", Type = "FIXED_PER_UNIT", Rate = "100" })),

        Case("empty cart", "COP", 0, "HALF_UP", false, E("0", "0", "0", "0")),

        Case("document discount 10% over two taxed lines", "COP", 0, "HALF_UP", false,
            E("27000", "3000", "5130", "32130", null, [B("IVA 19%", "19", "01", "27000", "5130")],
                L("a", "10000", "0", "1000", "9000", "1710", "10710"), L("b", "20000", "0", "2000", "18000", "3420", "21420")),
            Percent("10"), null, Line("a", "10000", "1", true, null, Iva19), Line("b", "20000", "1", true, null, Iva19)),

        Case("100% document discount leaves nothing to tax", "COP", 0, "HALF_UP", false,
            E("0", "5000", "0", "0", null, null, L("a", "5000", "0", "5000", "0", "0", "0")),
            Percent("100"), null, Line("a", "5000", "1", true, null, Iva19)),

        Case("exempt rate (0%) still shows in the breakdown", "COP", 0, "HALF_UP", false,
            E("5000", "0", "0", "5000", null, [B("Exento 0%", "0", "01", "5000", "0")], L("a", "5000", "0", "0", "5000", "0", "5000")),
            null, null, Line("a", "5000", "1", true, null, new CaseTax { Name = "Exento 0%", Rate = "0", FiscalCode = "01" })),

        Case("breakdown groups lines by rate (IVA 19% and 5%)", "COP", 0, "HALF_UP", false,
            E("3000", "0", "290", "3290", null, [B("IVA 19%", "19", "01", "1000", "190"), B("IVA 5%", "5", "01", "2000", "100")],
                L("a", "1000", "0", "0", "1000", "190", "1190"), L("b", "2000", "0", "0", "2000", "100", "2100")),
            null, null, Line("a", "1000", "1", true, null, Iva19), Line("b", "1000", "2", true, null, Iva5)),

        Case("USD included: 1.19 with 19% -> 1.00 + 0.19", "USD", 2, "HALF_UP", true,
            E("1.00", "0", "0.19", "1.19", null, null, L("a", "1.19", "0", "0", "1.00", "0.19", "1.19")),
            null, null, Line("a", "1.19", "1", true, null, Iva19)),

        Case("USD included: 0.99 with 19% -> the base absorbs the rounding (0.83 + 0.16)", "USD", 2, "HALF_UP", true,
            E("0.83", "0", "0.16", "0.99", null, null, L("a", "0.99", "0", "0", "0.83", "0.16", "0.99")),
            null, null, Line("a", "0.99", "1", true, null, Iva19)),

        Case("COP included: 10000 with 19% -> 8403 + 1597 (the line adds up exactly)", "COP", 0, "HALF_UP", true,
            E("8403", "0", "1597", "10000", null, null, L("a", "10000", "0", "0", "8403", "1597", "10000")),
            null, null, Line("a", "10000", "1", true, null, Iva19)),

        Case("weight included: 0.250 kg x 12000 = 3000 with 19%", "COP", 0, "HALF_UP", true,
            E("2521", "0", "479", "3000", null, null, L("a", "3000", "0", "0", "2521", "479", "3000")),
            null, null, Line("a", "12000", "0.250", true, null, Iva19)),
    ];
}
