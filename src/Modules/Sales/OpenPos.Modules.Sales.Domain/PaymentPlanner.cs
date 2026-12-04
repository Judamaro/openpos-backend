// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain;

/// <summary>
/// Pure payment arithmetic (PAG-01, PAG-02): validates the payments of a sale, decides the cash rounding and settles the change.
/// </summary>
/// <remarks>
/// <b>Cash rounding</b> (PAG-01 RN-8): the adjustment is computed on the cash portion, <c>total - sum(non-cash)</c>, so it equals the adjustment of
/// the whole total when every payment is CASH, and it is 0 when no payment is CASH. <b>Change</b> (PAG-02 RN-1):
/// <c>sum(tendered of CASH) - (payable - sum(non-cash))</c>, never negative; it is taken from the cash payments in order (each net amount stays above
/// zero), and the stored <c>amount</c> of a CASH payment is its net, <c>tendered - change</c>, so the amounts of a sale always add up to the payable amount.
/// </remarks>
public static class PaymentPlanner
{
    /// <summary>The most payments a sale accepts (PAG-01 RN-2).</summary>
    public const int MaxPayments = 5;

    /// <summary>Shortest reference of a method that requires one (PAG-01 RN-4).</summary>
    public const int MinReferenceLength = 4;

    /// <summary>Longest reference of a method that requires one (PAG-01 RN-4).</summary>
    public const int MaxReferenceLength = 12;

    /// <summary>Plans the payments of a sale.</summary>
    /// <param name="total">The total of the sale (before the cash rounding).</param>
    /// <param name="cashRoundingIncrement">The business cash rounding increment, if any.</param>
    /// <param name="roundingMode">The rounding mode.</param>
    /// <param name="payments">The payments the client sent.</param>
    /// <returns>The plan, or the validation error (TOO_MANY_PAYMENTS, REFERENCE_REQUIRED, PAYMENT_INSUFFICIENT, NON_CASH_OVERPAYMENT, TENDERED_LESS_THAN_AMOUNT...).</returns>
    public static Result<PaymentPlan> Plan(decimal total, decimal? cashRoundingIncrement, RoundingMode roundingMode, IReadOnlyList<PaymentInput> payments)
    {
        if (payments.Count > MaxPayments)
        {
            return SaleErrors.TooManyPayments(MaxPayments);
        }

        for (var index = 0; index < payments.Count; index++)
        {
            var invalid = ValidateInput(payments[index], index);
            if (invalid.IsFailure)
            {
                return invalid.Error;
            }
        }

        var nonCash = payments.Where(payment => payment.Kind != PaymentKind.Cash).Sum(payment => payment.Amount);
        var cashPayments = payments.Where(payment => payment.Kind == PaymentKind.Cash).ToList();
        var adjustment = cashPayments.Count > 0 ? CashRounding.Adjustment(Math.Max(total - nonCash, 0m), cashRoundingIncrement, roundingMode) : 0m;
        var payable = total + adjustment;

        if (nonCash > payable)
        {
            return SaleErrors.NonCashOverpayment(nonCash - payable);
        }

        var cashDue = payable - nonCash;
        var tenderedSum = cashPayments.Sum(payment => payment.TenderedAmount ?? payment.Amount);
        if (tenderedSum < cashDue)
        {
            return SaleErrors.PaymentInsufficient(cashDue - tenderedSum);
        }

        if (cashPayments.Count > 0 && cashDue <= 0m)
        {
            return SaleErrors.NonCashOverpayment(0m, "The other payments already cover the sale: remove the cash payment");
        }

        var planned = new List<PlannedPayment>(payments.Count);
        var remaining = cashDue;
        foreach (var payment in payments)
        {
            if (payment.Kind != PaymentKind.Cash)
            {
                planned.Add(new PlannedPayment(payment, payment.Amount, null, 0m));
                continue;
            }

            var tendered = payment.TenderedAmount ?? payment.Amount;
            var net = Math.Min(tendered, remaining);
            if (net <= 0m)
            {
                return SaleErrors.CashPaymentNotNeeded(planned.Count);
            }

            remaining -= net;
            planned.Add(new PlannedPayment(payment, net, tendered, tendered - net));
        }

        return new PaymentPlan(adjustment, payable, payable, tenderedSum - cashDue, planned);
    }

    /// <summary>
    /// Plans an installment of a layaway (PAG-03 RN-1 and RN-3). It <b>completes</b> the sale when the payments reach what is still pending (judged on the
    /// amounts, so the tendered money of a cash payment never turns a deposit into a completion; it only decides when the amounts reach the pending amount but
    /// not its cash rounding); then the plan is the one of <see cref="Plan"/> over the
    /// pending amount: cash rounding on the cash portion, change, and excess only in cash. Otherwise it is a <b>partial</b> payment: every payment counts for
    /// its <c>amount</c>, a cash payment may be tendered with more (the change is the difference) and no rounding applies.
    /// </summary>
    /// <param name="total">The total of the sale (before the cash rounding).</param>
    /// <param name="alreadyPaid">What the earlier installments paid, net of change.</param>
    /// <param name="cashRoundingIncrement">The business cash rounding increment, if any.</param>
    /// <param name="roundingMode">The rounding mode.</param>
    /// <param name="payments">The payments of this installment.</param>
    /// <returns>The installment plan, or the validation error (TOO_MANY_PAYMENTS, REFERENCE_REQUIRED, NON_CASH_OVERPAYMENT, PAYMENT_INSUFFICIENT...).</returns>
    public static Result<InstallmentPlan> PlanInstallment(decimal total, decimal alreadyPaid, decimal? cashRoundingIncrement, RoundingMode roundingMode, IReadOnlyList<PaymentInput> payments)
    {
        if (payments.Count == 0)
        {
            return SaleErrors.Required("payments", "send at least one payment");
        }

        if (payments.Count > MaxPayments)
        {
            return SaleErrors.TooManyPayments(MaxPayments);
        }

        for (var index = 0; index < payments.Count; index++)
        {
            var invalid = ValidateInput(payments[index], index);
            if (invalid.IsFailure)
            {
                return invalid.Error;
            }
        }

        var pending = Math.Max(total - alreadyPaid, 0m);
        var byAmount = payments.Select(payment => payment with { TenderedAmount = null }).ToList();
        var completion = Plan(pending, cashRoundingIncrement, roundingMode, byAmount);
        if (completion.IsSuccess)
        {
            var settled = Plan(pending, cashRoundingIncrement, roundingMode, payments);
            return settled.IsSuccess ? new InstallmentPlan(true, settled.Value) : settled.Error;
        }

        var sum = payments.Sum(payment => payment.Amount);
        var nonCash = payments.Where(payment => payment.Kind != PaymentKind.Cash).Sum(payment => payment.Amount);
        var roundedAway = completion.Error.Code == ErrorCodes.NonCashOverpayment && nonCash < pending && sum < pending;
        if (completion.Error.Code != ErrorCodes.PaymentInsufficient && !roundedAway)
        {
            // Another rule failed: non-cash overpayment, references... A NON_CASH_OVERPAYMENT of a request that does not reach the pending amount is only
            // the cash remainder rounding to zero, so it is a partial installment (no rounding applies to it).
            return completion.Error;
        }

        if (sum >= pending)
        {
            // The amounts reach the pending amount but not its cash rounding: what the customer tendered decides (it may cover the rounding up).
            var settled = Plan(pending, cashRoundingIncrement, roundingMode, payments);
            return settled.IsSuccess ? new InstallmentPlan(true, settled.Value) : settled.Error;
        }

        var planned = new List<PlannedPayment>(payments.Count);
        foreach (var payment in payments)
        {
            planned.Add(payment.Kind == PaymentKind.Cash
                ? new PlannedPayment(payment, payment.Amount, payment.TenderedAmount ?? payment.Amount, (payment.TenderedAmount ?? payment.Amount) - payment.Amount)
                : new PlannedPayment(payment, payment.Amount, null, 0m));
        }

        return new InstallmentPlan(false, new PaymentPlan(0m, pending, sum, planned.Sum(item => item.ChangeAmount), planned));
    }

    private static Result ValidateInput(PaymentInput payment, int index)
    {
        if (payment.Amount <= 0m)
        {
            return SaleErrors.InvalidPaymentAmount(index);
        }

        if (payment.Kind == PaymentKind.Cash)
        {
            if (payment.TenderedAmount is { } tendered && tendered < payment.Amount)
            {
                return SaleErrors.TenderedLessThanAmount(index);
            }
        }
        else if (payment.TenderedAmount is not null)
        {
            return SaleErrors.TenderedOnlyForCash(index);
        }

        var reference = payment.Reference?.Trim() ?? string.Empty;
        var required = payment.RequiresReference || payment.Kind == PaymentKind.Transfer;
        if (required && reference.Length is < MinReferenceLength or > MaxReferenceLength)
        {
            return SaleErrors.ReferenceRequired(index, MinReferenceLength, MaxReferenceLength);
        }

        return Result.Success();
    }
}
