// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Tests;

/// <summary>PAG-03: the layaway state machine, the deposit rules, the accumulation of installments and the settings ranges.</summary>
public sealed class LayawayTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    private static PaymentInput Cash(decimal amount, decimal? tendered = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "cash", "Efectivo", PaymentKind.Cash, false, true, amount, tendered, null);

    private static PaymentInput Card(decimal amount) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "card", "Tarjeta", PaymentKind.Card, true, false, amount, null, "482913");

    private static Sale NewSale(decimal price = 300000m)
    {
        var sale = Sale.Create(new NewSale(null, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "COP", 0, RoundingMode.HalfUp, false), Now).Value;
        Assert.True(sale.AddLine(new LineSpec(Guid.NewGuid(), "SKU-1", "Nevera", price, false, SellBy.Unit, null, false, TaxProfileSnapshot.None), 1m, Now).IsSuccess);
        return sale;
    }

    private static PaymentPlan Partial(decimal total, decimal paid, params PaymentInput[] payments)
    {
        var result = PaymentPlanner.PlanInstallment(total, paid, null, RoundingMode.HalfUp, payments);
        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : string.Empty);
        Assert.False(result.Value.CompletesSale);
        return result.Value.Plan;
    }

    // ----- state machine ------------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(SaleStatus.Draft, SaleStatus.PartiallyPaid, true)]
    [InlineData(SaleStatus.PartiallyPaid, SaleStatus.Completed, true)]
    [InlineData(SaleStatus.PartiallyPaid, SaleStatus.Cancelled, true)]
    [InlineData(SaleStatus.PartiallyPaid, SaleStatus.Voided, false)]
    [InlineData(SaleStatus.PartiallyPaid, SaleStatus.Discarded, false)]
    [InlineData(SaleStatus.PartiallyPaid, SaleStatus.Draft, false)]
    [InlineData(SaleStatus.Parked, SaleStatus.PartiallyPaid, false)]
    [InlineData(SaleStatus.Cancelled, SaleStatus.Completed, false)]
    [InlineData(SaleStatus.Cancelled, SaleStatus.Voided, false)]
    [InlineData(SaleStatus.Completed, SaleStatus.Cancelled, false)]
    public void CanTransition_FollowsTheLayawayTable(SaleStatus from, SaleStatus to, bool allowed) =>
        Assert.Equal(allowed, SaleStatusRules.CanTransition(from, to));

    [Fact]
    public void ALayaway_IsNotEditablePurgeableNorABlockerOfTheSessionClosing()
    {
        Assert.False(SaleStatusRules.IsEditable(SaleStatus.PartiallyPaid));
        Assert.False(SaleStatusRules.IsPurgeable(SaleStatus.PartiallyPaid));
        Assert.False(SaleStatusRules.BlocksSessionClosing(SaleStatus.PartiallyPaid));
        Assert.True(SaleStatusRules.HoldsReservation(SaleStatus.PartiallyPaid));
        Assert.False(SaleStatusRules.HoldsReservation(SaleStatus.Cancelled));
    }

    [Fact]
    public void StartLayaway_FreezesTheSaleAndRecordsTheDeposit()
    {
        var sale = NewSale();
        var session = Guid.NewGuid();

        var started = sale.StartLayaway(Partial(300000m, 0m, Cash(60000m)), session, Now.AddDays(30), Now);

        Assert.True(started.IsSuccess);
        Assert.Equal(SaleStatus.PartiallyPaid, sale.Status);
        Assert.Null(sale.TicketNumber);
        Assert.Equal(60000m, sale.PaidTotal);
        Assert.Equal(240000m, sale.LayawayBalance);
        Assert.Equal(Now.AddDays(30), sale.LayawayExpiresAt);
        Assert.Equal(session, Assert.Single(sale.Payments).CashSessionId);
        Assert.False(sale.IsEditable);
        Assert.Equal(ErrorCodes.SaleNotEditable, sale.AddLine(new LineSpec(Guid.NewGuid(), "X", "X", 1m, false, SellBy.Unit, null, false, TaxProfileSnapshot.None), 1m, Now).Error.Code);
    }

    [Fact]
    public void StartLayaway_OfAnEmptySaleOrWithAPastExpiry_IsRejected()
    {
        var empty = Sale.Create(new NewSale(null, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "COP", 0, RoundingMode.HalfUp, false), Now).Value;
        Assert.Equal(ErrorCodes.EmptySale, empty.StartLayaway(Partial(10m, 0m, Cash(1m)), Guid.NewGuid(), Now.AddDays(1), Now).Error.Code);

        var sale = NewSale();
        var rejected = sale.StartLayaway(Partial(300000m, 0m, Cash(60000m)), Guid.NewGuid(), Now, Now);
        Assert.True(rejected.IsFailure);
        Assert.Equal(SaleStatus.Draft, sale.Status);
    }

    [Fact]
    public void AddLayawayPayments_AccumulatesAndKeepsTheSessionOfEachPayment()
    {
        var sale = NewSale();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        sale.StartLayaway(Partial(300000m, 0m, Cash(60000m)), first, Now.AddDays(30), Now);

        var added = sale.AddLayawayPayments(Partial(300000m, sale.PaidTotal, Card(100000m)), second, Now.AddDays(1));

        Assert.True(added.IsSuccess);
        Assert.Equal(SaleStatus.PartiallyPaid, sale.Status);
        Assert.Equal(160000m, sale.PaidTotal);
        Assert.Equal(140000m, sale.LayawayBalance);
        Assert.Equal([0, 1], sale.Payments.Select(payment => payment.Position));
        Assert.Equal([first, second], sale.Payments.Select(payment => payment.CashSessionId));
    }

    [Fact]
    public void AddLayawayPayments_OnADraft_ReturnsSaleNotPartiallyPaid() =>
        Assert.Equal(ErrorCodes.SaleNotPartiallyPaid, NewSale().AddLayawayPayments(Partial(300000m, 0m, Cash(60000m)), Guid.NewGuid(), Now).Error.Code);

    [Fact]
    public void CompleteLayaway_TakesTheTicketAndMovesTheSaleToTheRegisterThatCompletesIt()
    {
        var sale = NewSale();
        sale.StartLayaway(Partial(300000m, 0m, Cash(60000m)), Guid.NewGuid(), Now.AddDays(30), Now);
        var final = PaymentPlanner.PlanInstallment(300000m, sale.PaidTotal, null, RoundingMode.HalfUp, [Card(240000m)]);
        Assert.True(final.Value.CompletesSale);
        var register = Guid.NewGuid();
        var terminal = Guid.NewGuid();
        var session = Guid.NewGuid();
        var cashier = Guid.NewGuid();

        var completed = sale.CompleteLayaway("B-00000007", final.Value.Plan, register, terminal, session, cashier, Now.AddDays(2));

        Assert.True(completed.IsSuccess);
        Assert.Equal(SaleStatus.Completed, sale.Status);
        Assert.Equal("B-00000007", sale.TicketNumber);
        Assert.Equal(300000m, sale.PaidTotal);
        Assert.Equal(Now.AddDays(2), sale.CompletedAt);
        Assert.Equal((register, terminal, session, cashier), (sale.RegisterId, sale.TerminalId, sale.CashSessionId, sale.CashierId));
        Assert.Equal(2, sale.Payments.Count);
        Assert.Equal(session, sale.Payments[1].CashSessionId);
        Assert.NotEqual(session, sale.Payments[0].CashSessionId);
    }

    [Fact]
    public void CompleteLayaway_WithCashRoundingOnTheLastInstallment_KeepsPaidEqualToTotalPlusAdjustment()
    {
        var sale = NewSale(1030m);
        var deposit = Partial(1030m, 0m, Card(300m));
        sale.StartLayaway(deposit, Guid.NewGuid(), Now.AddDays(30), Now);

        var final = PaymentPlanner.PlanInstallment(1030m, sale.PaidTotal, 50m, RoundingMode.HalfUp, [Cash(730m, 750m)]);

        Assert.True(final.IsSuccess);
        Assert.True(final.Value.CompletesSale);
        Assert.Equal(20m, final.Value.Plan.RoundingAdjustment);
        Assert.Equal(0m, final.Value.Plan.ChangeTotal);
        Assert.True(sale.CompleteLayaway("A-1", final.Value.Plan, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Now).IsSuccess);
        Assert.Equal(sale.Total + sale.RoundingAdjustment, sale.PaidTotal);
    }

    [Fact]
    public void CancelLayaway_RefundsThePaymentsAndRequiresAReason()
    {
        var sale = NewSale();
        sale.StartLayaway(Partial(300000m, 0m, Cash(60000m)), Guid.NewGuid(), Now.AddDays(30), Now);
        var who = Guid.NewGuid();

        Assert.Equal(ErrorCodes.ValidationFailed, sale.CancelLayaway("  ", who, Now).Error.Code);
        Assert.Equal(SaleStatus.PartiallyPaid, sale.Status);

        Assert.True(sale.CancelLayaway(" Cliente desiste ", who, Now.AddDays(3)).IsSuccess);
        Assert.Equal(SaleStatus.Cancelled, sale.Status);
        Assert.Equal("Cliente desiste", sale.CancelReason);
        Assert.Equal(who, sale.CancelledBy);
        Assert.Equal(Now.AddDays(3), sale.CancelledAt);
        Assert.All(sale.Payments, payment => Assert.Equal(PaymentStatus.Refunded, payment.Status));
        Assert.Equal(ErrorCodes.SaleNotPartiallyPaid, sale.CancelLayaway("otra vez", who, Now).Error.Code);
    }

    [Fact]
    public void ACancelledLayaway_CannotBeVoidedOrCompleted()
    {
        var sale = NewSale();
        sale.StartLayaway(Partial(300000m, 0m, Cash(60000m)), Guid.NewGuid(), Now.AddDays(30), Now);
        sale.CancelLayaway("x", Guid.NewGuid(), Now);

        Assert.Equal(ErrorCodes.SaleNotVoidable, sale.Void("TYPING_ERROR", null, Guid.NewGuid(), null, Now).Error.Code);
        Assert.Equal(ErrorCodes.SaleNotPartiallyPaid, sale.CompleteLayaway("A-1", Partial(300000m, 0m, Cash(1m)), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Now).Error.Code);
    }

    // ----- installments --------------------------------------------------------------------------------------------------------------

    [Fact]
    public void PlanInstallment_BelowThePending_IsPartialAndCashChangeIsTheDifferenceToTheTendered()
    {
        var plan = Partial(300000m, 0m, Cash(60000m, 100000m));

        Assert.Equal(60000m, plan.PaidTotal);
        Assert.Equal(40000m, plan.ChangeTotal);
        Assert.Equal(60000m, plan.Payments[0].Amount);
        Assert.Equal(0m, plan.RoundingAdjustment);
    }

    [Fact]
    public void PlanInstallment_CashRemainderRoundingToZero_ButBelowThePending_IsPartial()
    {
        var result = PaymentPlanner.PlanInstallment(10020m, 0m, 50m, RoundingMode.HalfUp, [Card(10000m), Cash(10m)]);

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : string.Empty);
        Assert.False(result.Value.CompletesSale);
        Assert.Equal(10010m, result.Value.Plan.PaidTotal);
    }

    [Theory]
    [InlineData(10020, 10)]
    [InlineData(10030, 0)]
    public void PlanInstallment_NonCashCoveringThePending_WithCashOrAbove_IsRejected(int card, int cash)
    {
        PaymentInput[] payments = cash > 0 ? [Card(card), Cash(cash)] : [Card(card)];

        var result = PaymentPlanner.PlanInstallment(10020m, 0m, 50m, RoundingMode.HalfUp, payments);

        Assert.True(result.IsFailure);
        Assert.Equal(ErrorCodes.NonCashOverpayment, result.Error.Code);
    }

    [Fact]
    public void PlanInstallment_TenderedMoreThanThePendingButAmountsBelow_StaysPartial()
    {
        var result = PaymentPlanner.PlanInstallment(300000m, 0m, null, RoundingMode.HalfUp, [Cash(60000m, 400000m)]);

        Assert.True(result.IsSuccess);
        Assert.False(result.Value.CompletesSale);
    }

    [Fact]
    public void PlanInstallment_ReachingThePending_CompletesWithChangeOnlyInCash()
    {
        var result = PaymentPlanner.PlanInstallment(300000m, 60000m, null, RoundingMode.HalfUp, [Cash(240000m, 250000m)]);

        Assert.True(result.Value.CompletesSale);
        Assert.Equal(10000m, result.Value.Plan.ChangeTotal);
        Assert.Equal(240000m, result.Value.Plan.PaidTotal);
    }

    [Fact]
    public void PlanInstallment_NonCashAbovePending_IsRejected()
    {
        var result = PaymentPlanner.PlanInstallment(300000m, 60000m, null, RoundingMode.HalfUp, [Card(250000m)]);

        Assert.Equal(ErrorCodes.NonCashOverpayment, result.Error.Code);
    }

    [Fact]
    public void PlanInstallment_WithoutPaymentsOrWithTooMany_IsRejected()
    {
        Assert.True(PaymentPlanner.PlanInstallment(100m, 0m, null, RoundingMode.HalfUp, []).IsFailure);
        var six = Enumerable.Range(0, 6).Select(_ => Card(1m)).ToList();
        Assert.Equal(ErrorCodes.TooManyPayments, PaymentPlanner.PlanInstallment(100m, 0m, null, RoundingMode.HalfUp, six).Error.Code);
    }

    [Fact]
    public void PlanInstallment_AmountsReachingThePendingButNotItsCashRounding_IsInsufficientNotPartial()
    {
        // 1030 pending, cash rounds up to 1050: paying 1030 in cash is not enough, and it is not a partial payment either.
        var result = PaymentPlanner.PlanInstallment(1030m, 0m, 50m, RoundingMode.HalfUp, [Cash(1030m)]);

        Assert.Equal(ErrorCodes.PaymentInsufficient, result.Error.Code);
    }

    [Fact]
    public void PlanInstallment_CashRoundedDown_CompletesWithTheRoundedAmount()
    {
        var result = PaymentPlanner.PlanInstallment(1010m, 0m, 50m, RoundingMode.HalfUp, [Cash(1000m)]);

        Assert.True(result.Value.CompletesSale);
        Assert.Equal(-10m, result.Value.Plan.RoundingAdjustment);
    }

    // ----- deposit, expiry and settings ----------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(300000, 20, 0, 60000)]
    [InlineData(100, 20, 0, 20)]
    [InlineData(999, 20, 0, 200)]
    [InlineData(1000, 0, 0, 0)]
    [InlineData(1000, 100, 0, 1000)]
    [InlineData(1050, 15, 2, 157.5)]
    public void MinimumDeposit_IsThePercentOfTheTotalRoundedToTheCurrency(decimal total, decimal percent, int minorUnits, decimal expected) =>
        Assert.Equal(expected, LayawayRules.MinimumDeposit(total, percent, minorUnits));

    [Fact]
    public void Expiry_DefaultsToTheDaysOfTheSettingsAndIsNeverAutomatic()
    {
        Assert.Equal(Now.AddDays(30), LayawayRules.DefaultExpiry(Now, 30));
        Assert.False(LayawayRules.IsExpired(Now.AddDays(1), Now));
        Assert.True(LayawayRules.IsExpired(Now.AddDays(-1), Now));
        Assert.False(LayawayRules.IsExpired(null, Now));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(99.99, true)]
    [InlineData(100, false)]
    [InlineData(12.5, true)]
    [InlineData(-1, false)]
    [InlineData(100.01, false)]
    [InlineData(10.123, false)]
    public void Percent_MustBeFromZeroToLessThan100WithTwoDecimals(decimal percent, bool valid) => Assert.Equal(valid, LayawayRules.IsValidPercent(percent));

    [Theory]
    [InlineData(1, true)]
    [InlineData(365, true)]
    [InlineData(0, false)]
    [InlineData(366, false)]
    public void Days_MustBeBetween1And365(int days, bool valid) => Assert.Equal(valid, LayawayRules.IsValidDays(days));

    [Fact]
    public void SalesSettings_StartWithTheDefaultsAndUpdateOnlyWhatIsSent()
    {
        var settings = SalesSettings.Defaults();
        Assert.Equal((20m, 30), (settings.LayawayMinDepositPercent, settings.LayawayDays));

        Assert.True(settings.Update(35m, null, Guid.NewGuid(), Now).IsSuccess);
        Assert.Equal((35m, 30), (settings.LayawayMinDepositPercent, settings.LayawayDays));

        Assert.True(settings.Update(null, 60, null, Now).IsSuccess);
        Assert.Equal((35m, 60), (settings.LayawayMinDepositPercent, settings.LayawayDays));

        Assert.True(settings.Update(101m, null, null, Now).IsFailure);
        Assert.True(settings.Update(null, 0, null, Now).IsFailure);
        Assert.Equal((35m, 60), (settings.LayawayMinDepositPercent, settings.LayawayDays));
    }
}
