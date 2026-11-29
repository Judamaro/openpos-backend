// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Tests;

/// <summary>PAG-01 and PAG-02 arithmetic: change, cash rounding, coverage and the validation errors.</summary>
public sealed class PaymentPlannerTests
{
    private static PaymentInput Cash(decimal amount, decimal? tendered = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "cash", "Efectivo", PaymentKind.Cash, false, true, amount, tendered, null);

    private static PaymentInput Card(decimal amount, string? reference = "482913") =>
        new(Guid.NewGuid(), Guid.NewGuid(), "card", "Tarjeta", PaymentKind.Card, true, false, amount, null, reference);

    private static PaymentPlan Plan(decimal total, decimal? increment, params PaymentInput[] payments)
    {
        var result = PaymentPlanner.Plan(total, increment, RoundingMode.HalfUp, payments);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : string.Empty);
        return result.Value;
    }

    private static string Failure(decimal total, decimal? increment, params PaymentInput[] payments)
    {
        var result = PaymentPlanner.Plan(total, increment, RoundingMode.HalfUp, payments);
        Assert.True(result.IsFailure);
        return result.Error.Code;
    }

    [Fact]
    public void Plan_WithBigBill_ReturnsChangeAndNetCashAmount()
    {
        var plan = Plan(11900m, null, Cash(50000m, 50000m));

        Assert.Equal(38100m, plan.ChangeTotal);
        Assert.Equal(11900m, plan.Payments[0].Amount);
        Assert.Equal(11900m, plan.PaidTotal);
    }

    [Fact]
    public void Plan_WithMixedPayment_HasNoChange()
    {
        var plan = Plan(35700m, null, Cash(20000m, 20000m), Card(15700m));

        Assert.Equal(0m, plan.ChangeTotal);
        Assert.Equal(35700m, plan.Payments.Sum(payment => payment.Amount));
    }

    [Fact]
    public void Plan_WithAllCashAndIncrement_RoundsTheWholeTotal()
    {
        var plan = Plan(1030m, 50m, Cash(1050m));

        Assert.Equal(20m, plan.RoundingAdjustment);
        Assert.Equal(1050m, plan.Payable);
    }

    [Fact]
    public void Plan_WithMixedPaymentAndIncrement_RoundsOnlyTheCashPortion()
    {
        var plan = Plan(10030m, 100m, Card(5010m), Cash(5000m));

        Assert.Equal(-20m, plan.RoundingAdjustment);
        Assert.Equal(10010m, plan.Payable);
    }

    [Fact]
    public void Plan_WithoutCash_DoesNotRound()
    {
        var plan = Plan(1030m, 50m, Card(1030m));

        Assert.Equal(0m, plan.RoundingAdjustment);
    }

    [Fact]
    public void Plan_WithTwoCashPayments_TakesTheChangeFromTheFirstThatCoversIt()
    {
        var plan = Plan(12000m, null, Cash(10000m, 10000m), Cash(50000m, 50000m));

        Assert.Equal(48000m, plan.ChangeTotal);
        Assert.Equal(10000m, plan.Payments[0].Amount);
        Assert.Equal(2000m, plan.Payments[1].Amount);
        Assert.Equal(12000m, plan.PaidTotal);
    }

    [Fact]
    public void Plan_WithMoreThanFivePayments_ReturnsTooManyPayments() =>
        Assert.Equal("TOO_MANY_PAYMENTS", Failure(6000m, null, Enumerable.Range(0, 6).Select(_ => Cash(1000m)).ToArray()));

    [Fact]
    public void Plan_WithShortCash_ReturnsPaymentInsufficientWithPending()
    {
        var result = PaymentPlanner.Plan(6000m, null, RoundingMode.HalfUp, [Cash(4000m)]);

        Assert.Equal("PAYMENT_INSUFFICIENT", result.Error.Code);
        Assert.Equal("2000.0000", result.Error.Extensions!["pending"]);
    }

    [Fact]
    public void Plan_WithCardAbovePending_ReturnsNonCashOverpayment() =>
        Assert.Equal("NON_CASH_OVERPAYMENT", Failure(6000m, null, Card(7000m)));

    [Fact]
    public void Plan_WithCashWhenOthersCoverTheSale_ReturnsNonCashOverpayment() =>
        Assert.Equal("NON_CASH_OVERPAYMENT", Failure(6000m, null, Card(6000m), Cash(1000m)));

    [Fact]
    public void Plan_WithTenderedBelowAmount_ReturnsTenderedLessThanAmount() =>
        Assert.Equal("TENDERED_LESS_THAN_AMOUNT", Failure(6000m, null, Cash(6000m, 5000m)));

    [Theory]
    [InlineData(null)]
    [InlineData("123")]
    [InlineData("1234567890123")]
    public void Plan_WithBadReference_ReturnsReferenceRequired(string? reference) =>
        Assert.Equal("REFERENCE_REQUIRED", Failure(6000m, null, Card(6000m, reference)));

    [Fact]
    public void Plan_WithTransferWithoutReference_ReturnsReferenceRequired()
    {
        var transfer = new PaymentInput(null, Guid.NewGuid(), "transfer", "Transferencia", PaymentKind.Transfer, false, false, 6000m, null, null);

        Assert.Equal("REFERENCE_REQUIRED", Failure(6000m, null, transfer));
    }

    [Fact]
    public void Plan_WithZeroAmount_ReturnsValidationFailed() =>
        Assert.Equal("VALIDATION_FAILED", Failure(6000m, null, Cash(0m)));

    [Fact]
    public void Plan_Always_NeverReturnsNegativeChange()
    {
        var random = new Random(42);
        for (var i = 0; i < 500; i++)
        {
            var total = random.Next(1, 100000);
            var plan = PaymentPlanner.Plan(total, null, RoundingMode.HalfUp, [Cash(total, total + random.Next(0, 50000))]);

            Assert.True(plan.IsSuccess);
            Assert.True(plan.Value.ChangeTotal >= 0);
            Assert.Equal(plan.Value.Payable, plan.Value.Payments.Sum(payment => payment.Amount));
        }
    }
}
