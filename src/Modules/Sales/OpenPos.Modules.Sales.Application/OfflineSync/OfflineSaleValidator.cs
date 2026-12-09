// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.OfflineSync;

/// <summary>
/// The coherence check of the document of an offline sale (OFF-02 RN-6): the arithmetic of every line and of the totals with the minor units of the currency,
/// and that the payments cover the total. It does not recalculate prices or taxes (that is the recalculation, which only opens a conflict).
/// </summary>
internal static class OfflineSaleValidator
{
    /// <summary>Most payments a sale may have.</summary>
    public const int MaxPayments = PaymentPlanner.MaxPayments;

    /// <summary>Checks the document.</summary>
    /// <param name="sale">The document.</param>
    /// <param name="minorUnits">The minor units of the currency.</param>
    /// <param name="mode">The rounding mode of the business.</param>
    /// <returns>Success, or SALE_INVALID with what does not add up.</returns>
    public static Result Validate(OfflineSale sale, int minorUnits, RoundingMode mode)
    {
        var problem = FirstProblem(sale, minorUnits, mode);
        return problem is null ? Result.Success() : SaleErrors.OfflineInvalid(problem);
    }

    private static string? FirstProblem(OfflineSale sale, int minor, RoundingMode mode)
    {
        if (sale.Id == Guid.Empty)
        {
            return "sale.id must not be empty";
        }

        if (string.IsNullOrWhiteSpace(sale.TicketNumber) || sale.TicketNumber.Length > 40)
        {
            return "sale.ticket_number is required (at most 40 characters)";
        }

        if (sale.Lines is not { Count: > 0 })
        {
            return "the sale has no lines";
        }

        if (sale.Lines.Count > QuantityRules.MaxLines)
        {
            return $"the sale has more than {QuantityRules.MaxLines} lines";
        }

        var ids = new HashSet<Guid>();
        var figures = new List<OfflineSaleFigures>();
        for (var index = 0; index < sale.Lines.Count; index++)
        {
            var line = sale.Lines[index];
            var path = $"sale.lines[{index}]";
            if (line.Id == Guid.Empty || !ids.Add(line.Id))
            {
                return $"{path}.id must be a unique id";
            }

            if (line.Quantity <= 0 || line.UnitPrice < 0)
            {
                return $"{path}: the quantity must be positive and the unit price must not be negative";
            }

            var problem = CheckLine(line, path, minor, mode);
            if (problem is not null)
            {
                return problem;
            }

            figures.Add(line.Figures);
            for (var m = 0; m < (line.Modifiers?.Count ?? 0); m++)
            {
                var modifier = line.Modifiers![m];
                var modifierPath = $"{path}.modifiers[{m}]";
                if (modifier.Id is { } modifierId && (modifierId == Guid.Empty || !ids.Add(modifierId)))
                {
                    return $"{modifierPath}.id must be a unique id";
                }

                if (modifier.UnitPrice < 0)
                {
                    return $"{modifierPath}: the price must not be negative";
                }

                var modifierProblem = CheckAmounts(modifierPath, modifier.UnitPrice, line.Quantity, null, modifier.Figures, minor, mode);
                if (modifierProblem is not null)
                {
                    return modifierProblem;
                }

                figures.Add(modifier.Figures);
            }
        }

        var shares = figures.Sum(item => item.DocumentDiscountShare);
        if (sale.DocumentDiscount is null && shares != 0m)
        {
            return "a line carries a share of the document discount but the sale has none";
        }

        var totals = sale.Totals;
        if (totals is null)
        {
            return "sale.totals are required";
        }

        if (totals.Subtotal != figures.Sum(item => item.NetAmount))
        {
            return "totals.subtotal is not the sum of the net amounts of the lines";
        }

        if (totals.DiscountTotal != figures.Sum(item => item.DiscountAmount + item.DocumentDiscountShare))
        {
            return "totals.discount_total is not the sum of the discounts of the lines";
        }

        if (totals.TaxTotal != figures.Sum(item => item.TaxAmount))
        {
            return "totals.tax_total is not the sum of the taxes of the lines";
        }

        if (totals.Total != totals.Subtotal + totals.TaxTotal)
        {
            return "totals.total is not subtotal plus tax_total";
        }

        if (!IsRounded(minor, totals.Subtotal, totals.DiscountTotal, totals.TaxTotal, totals.Total, totals.RoundingAdjustment))
        {
            return $"the totals have more than {minor} decimals";
        }

        return CheckPayments(sale, minor);
    }

    private static string? CheckLine(OfflineSaleLine line, string path, int minor, RoundingMode mode)
    {
        DiscountInput? discount = null;
        if (line.DiscountType is not null)
        {
            if (!TryKind(line.DiscountType, out var kind) || line.DiscountValue is not > 0m || (kind == DiscountKind.Percent && line.DiscountValue > 100m))
            {
                return $"{path}: the discount needs a type (PERCENT or AMOUNT) and a positive value";
            }

            discount = new DiscountInput(kind, line.DiscountValue.Value);
        }
        else if (line.DiscountValue is not null)
        {
            return $"{path}: discount_value without discount_type";
        }

        return CheckAmounts(path, line.UnitPrice, line.Quantity, discount, line.Figures, minor, mode);
    }

    private static string? CheckAmounts(string path, decimal unitPrice, decimal quantity, DiscountInput? discount, OfflineSaleFigures figures, int minor, RoundingMode mode)
    {
        var gross = Rounding.Round(unitPrice * quantity, minor, mode);
        if (figures.GrossAmount != gross)
        {
            return $"{path}: gross_amount is {figures.GrossAmount.ToString(CultureInfo.InvariantCulture)} but unit price times quantity is {gross.ToString(CultureInfo.InvariantCulture)}";
        }

        if (figures.DiscountAmount < 0m || figures.DiscountAmount > gross)
        {
            return $"{path}: discount_amount must be between 0 and the gross amount";
        }

        if (discount is null)
        {
            if (figures.DiscountAmount != 0m)
            {
                return $"{path}: discount_amount without a discount";
            }
        }
        else
        {
            var expected = Math.Min(PricingEngine.DiscountAmount(discount, gross, minor, mode), gross);
            if (figures.DiscountAmount != expected)
            {
                return $"{path}: discount_amount is {figures.DiscountAmount.ToString(CultureInfo.InvariantCulture)} but the discount gives {expected.ToString(CultureInfo.InvariantCulture)}";
            }
        }

        var amount = gross - figures.DiscountAmount - figures.DocumentDiscountShare;
        if (figures.DocumentDiscountShare < 0m || amount < 0m)
        {
            return $"{path}: the document discount share must not be negative nor exceed what is left of the line";
        }

        if (figures.Taxes is null || figures.Taxes.Any(tax => tax.Amount < 0m || tax.Base < 0m || tax.Rate < 0m || !IsTaxType(tax.Type)))
        {
            return $"{path}: the taxes must have a known type (PERCENT or FIXED_PER_UNIT) and non-negative amounts";
        }

        if (figures.TaxAmount != figures.Taxes.Sum(tax => tax.Amount))
        {
            return $"{path}: tax_amount is not the sum of its taxes";
        }

        if (figures.Total != figures.NetAmount + figures.TaxAmount)
        {
            return $"{path}: total is not net_amount plus tax_amount";
        }

        // Prices without tax: the net amount is what is left after the discounts; with tax included the taxes are taken out of it (never below zero).
        if (figures.NetAmount != amount && figures.NetAmount != Math.Max(0m, amount - figures.TaxAmount))
        {
            return $"{path}: net_amount does not follow from the gross amount, the discounts and the taxes";
        }

        return IsRounded(minor, figures.GrossAmount, figures.DiscountAmount, figures.DocumentDiscountShare, figures.NetAmount, figures.TaxAmount, figures.Total)
            && figures.Taxes.All(tax => IsRounded(minor, tax.Base, tax.Amount))
            ? null
            : $"{path}: the amounts have more than {minor} decimals";
    }

    private static string? CheckPayments(OfflineSale sale, int minor)
    {
        if (sale.Payments is not { Count: > 0 })
        {
            return "the sale has no payments";
        }

        if (sale.Payments.Count > MaxPayments)
        {
            return $"the sale has more than {MaxPayments} payments";
        }

        var ids = new HashSet<Guid>();
        for (var index = 0; index < sale.Payments.Count; index++)
        {
            var payment = sale.Payments[index];
            var path = $"sale.payments[{index}]";
            if (payment.Amount <= 0m)
            {
                return $"{path}.amount must be positive";
            }

            if (payment.Id is { } id && (id == Guid.Empty || !ids.Add(id)))
            {
                return $"{path}.id must be a unique id";
            }

            if (payment.Tendered is { } tendered && tendered < payment.Amount)
            {
                return $"{path}: tendered is less than the amount";
            }

            if (!IsRounded(minor, payment.Amount, payment.Tendered ?? 0m))
            {
                return $"{path}: the amounts have more than {minor} decimals";
            }
        }

        // The amount of a payment is what it paid of the sale (the change is not in it), so the payments add up to exactly what the sale charges.
        var payable = sale.Totals.Total + sale.Totals.RoundingAdjustment;
        var paid = sale.Payments.Sum(payment => payment.Amount);
        return paid != payable
            ? $"the payments ({paid.ToString(CultureInfo.InvariantCulture)}) are not the total plus the rounding adjustment ({payable.ToString(CultureInfo.InvariantCulture)})"
            : null;
    }

    /// <summary>
    /// Checks the cash rounding adjustment of a sale that was charged under the settings of the bundle. It is rejected when it cannot be what any rule would give
    /// (an adjustment without a cash payment, a negative one that takes the whole total, or a positive one larger than the total: rounding to the
    /// nearest increment adds at most half of it, and only to a total of at least that half); otherwise it is accepted as charged, and the adjustment the current rule
    /// (<see cref="CashRounding"/> over what the non-cash payments leave to pay) would give is returned so the caller can open a conflict when it differs: the
    /// increment may have changed after the bundle was issued. The amounts of the terminal are never replaced.
    /// </summary>
    /// <param name="sale">The document.</param>
    /// <param name="payments">The payments with the kind of their method resolved.</param>
    /// <param name="cashRoundingIncrement">The business cash rounding increment, if any.</param>
    /// <param name="mode">The rounding mode of the business.</param>
    /// <returns>The adjustment the current rule gives, or SALE_INVALID.</returns>
    public static Result<decimal> CheckCashRounding(OfflineSale sale, IReadOnlyList<PaymentInput> payments, decimal? cashRoundingIncrement, RoundingMode mode)
    {
        var adjustment = sale.Totals.RoundingAdjustment;
        var hasCash = payments.Any(payment => payment.Kind == PaymentKind.Cash);
        if (!hasCash)
        {
            return adjustment == 0m
                ? 0m
                : SaleErrors.OfflineInvalid($"totals.rounding_adjustment is {adjustment.ToString(CultureInfo.InvariantCulture)} but the sale has no cash payment");
        }

        if (adjustment < 0m ? -adjustment >= sale.Totals.Total : adjustment > sale.Totals.Total)
        {
            return SaleErrors.OfflineInvalid($"totals.rounding_adjustment ({adjustment.ToString(CultureInfo.InvariantCulture)}) is out of range for the total ({sale.Totals.Total.ToString(CultureInfo.InvariantCulture)})");
        }

        var nonCash = payments.Where(payment => payment.Kind != PaymentKind.Cash).Sum(payment => payment.Amount);
        return CashRounding.Adjustment(Math.Max(sale.Totals.Total - nonCash, 0m), cashRoundingIncrement, mode);
    }

    /// <summary>Parses a discount kind name (<c>PERCENT</c> or <c>AMOUNT</c>, any casing).</summary>
    /// <param name="value">The name.</param>
    /// <param name="kind">The kind when valid.</param>
    /// <returns>True when the name is one of the two kinds.</returns>
    public static bool TryKind(string? value, out DiscountKind kind)
    {
        kind = default;
        if (string.Equals(value, "PERCENT", StringComparison.OrdinalIgnoreCase))
        {
            kind = DiscountKind.Percent;
            return true;
        }

        if (string.Equals(value, "AMOUNT", StringComparison.OrdinalIgnoreCase))
        {
            kind = DiscountKind.Amount;
            return true;
        }

        return false;
    }

    /// <summary>Parses a tax type name.</summary>
    /// <param name="value">The name.</param>
    /// <returns>True for <c>PERCENT</c> and <c>FIXED_PER_UNIT</c>.</returns>
    public static bool IsTaxType(string? value) =>
        string.Equals(value, "PERCENT", StringComparison.OrdinalIgnoreCase) || string.Equals(value, "FIXED_PER_UNIT", StringComparison.OrdinalIgnoreCase);

    private static bool IsRounded(int minor, params decimal[] values) => values.All(value => decimal.Round(value, minor) == value);
}
