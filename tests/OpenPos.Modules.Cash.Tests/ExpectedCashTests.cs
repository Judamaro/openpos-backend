// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Modules.Cash.Domain;

namespace OpenPos.Modules.Cash.Tests;

public sealed class ExpectedCashTests
{
    private static readonly Guid Cash = Guid.CreateVersion7();
    private static readonly Guid Card = Guid.CreateVersion7();
    private static readonly Guid Transfer = Guid.CreateVersion7();

    private static LedgerRow Row(EntryType type, PaymentKind kind, decimal amount, Guid? method = null) => new(type, kind, method ?? (kind == PaymentKind.Cash ? Cash : Card), amount);

    public static TheoryData<decimal, LedgerRow[], decimal> Cases => new()
    {
        // fondo, filas, esperado
        { 100000m, [], 100000m },
        { 0m, [], 0m },
        { 100000m, [Row(EntryType.SalePayment, PaymentKind.Cash, 350000m), Row(EntryType.MovementOut, PaymentKind.Cash, 200000m)], 250000m },
        { 100000m, [Row(EntryType.SalePayment, PaymentKind.Cash, 11900m)], 111900m },
        { 100000m, [Row(EntryType.SalePayment, PaymentKind.Cash, 20000m), Row(EntryType.SalePayment, PaymentKind.Card, 15700m)], 120000m },
        { 50000m, [Row(EntryType.MovementIn, PaymentKind.Cash, 30000m)], 80000m },
        { 50000m, [Row(EntryType.SalePayment, PaymentKind.Cash, 40000m), Row(EntryType.SaleRefund, PaymentKind.Cash, 15000m)], 75000m },
        { 50000m, [Row(EntryType.SaleRefund, PaymentKind.Card, 15000m)], 50000m },
        { 100000m, [Row(EntryType.SalePayment, PaymentKind.Cash, 100000m), Row(EntryType.MovementIn, PaymentKind.Cash, 5000m), Row(EntryType.MovementOut, PaymentKind.Cash, 30000m), Row(EntryType.SaleRefund, PaymentKind.Cash, 2000m)], 173000m },
        { 100000m, [Row(EntryType.VaultDrop, PaymentKind.Cash, 40000m)], 60000m },
        { 0m, [Row(EntryType.SalePayment, PaymentKind.Transfer, 99000m, Transfer)], 0m },
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public void Expected_cash_is_float_plus_cash_sales_plus_in_minus_out_minus_cash_refunds(decimal openingFloat, LedgerRow[] rows, decimal expected) =>
        ExpectedCashCalculator.Totals(openingFloat, rows).ExpectedCash.ShouldBe(expected);

    [Fact]
    public void The_closing_scenario_of_the_spec_expects_250000()
    {
        var totals = ExpectedCashCalculator.Totals(100000m, [Row(EntryType.SalePayment, PaymentKind.Cash, 350000m), Row(EntryType.MovementOut, PaymentKind.Cash, 200000m)]);

        totals.CashSales.ShouldBe(350000m);
        totals.MovementsOut.ShouldBe(200000m);
        totals.ExpectedCash.ShouldBe(250000m);
        CashDifferencePolicy.Difference(249000m, totals.ExpectedCash).ShouldBe(-1000m);
    }

    [Fact]
    public void Cash_sold_with_change_enters_the_ledger_net_of_change()
    {
        // PAG-02: 11900 paid with a 50000 bill: the drawer grows by 11900, not by 50000.
        var entry = CashSessionEntry.ForSalePayment(Guid.NewGuid(), Guid.NewGuid(), 0, Cash, PaymentKind.Cash, 11900m, 50000m, 38100m);

        entry.IsSuccess.ShouldBeTrue();
        entry.Value.Amount.ShouldBe(11900m);
        entry.Value.Type.ShouldBe(EntryType.SalePayment);
    }

    [Fact]
    public void Non_cash_payments_keep_their_amount_and_ignore_tendered_data()
    {
        var entry = CashSessionEntry.ForSalePayment(Guid.NewGuid(), Guid.NewGuid(), 1, Card, PaymentKind.Card, 15700m, null, 0m);

        entry.Value.Amount.ShouldBe(15700m);
        entry.Value.KindSnapshot.ShouldBe(PaymentKind.Card);
    }

    [Fact]
    public void A_cash_payment_whose_tendered_does_not_cover_the_change_is_rejected()
    {
        var entry = CashSessionEntry.ForSalePayment(Guid.NewGuid(), Guid.NewGuid(), 0, Cash, PaymentKind.Cash, 1000m, 1000m, 1000m);

        entry.IsFailure.ShouldBeTrue();
        entry.Error.Code.ShouldBe("TENDERED_LESS_THAN_AMOUNT");
    }

    [Fact]
    public void Non_cash_methods_are_expected_per_method_as_payments_minus_refunds()
    {
        LedgerRow[] rows =
        [
            Row(EntryType.SalePayment, PaymentKind.Card, 15700m, Card),
            Row(EntryType.SalePayment, PaymentKind.Card, 4300m, Card),
            Row(EntryType.SaleRefund, PaymentKind.Card, 5000m, Card),
            Row(EntryType.SalePayment, PaymentKind.Transfer, 99000m, Transfer),
            Row(EntryType.SalePayment, PaymentKind.Cash, 1000m),
        ];

        var byMethod = ExpectedCashCalculator.ByMethod(rows);

        byMethod.Count.ShouldBe(2);
        byMethod.Single(m => m.MethodId == Card).Expected.ShouldBe(15000m);
        byMethod.Single(m => m.MethodId == Transfer).Expected.ShouldBe(99000m);
    }

    [Fact]
    public void Random_ledgers_match_the_formula_written_out()
    {
        var random = new Random(20261126);
        for (var run = 0; run < 200; run++)
        {
            var opening = random.Next(0, 500) * 1000m;
            var rows = Enumerable.Range(0, random.Next(0, 30))
                .Select(_ => Row((EntryType)random.Next(0, 5), random.Next(0, 3) == 0 ? PaymentKind.Card : PaymentKind.Cash, random.Next(1, 200) * 100m))
                .ToList();

            var expected = opening
                + rows.Where(r => r is { Type: EntryType.SalePayment, Kind: PaymentKind.Cash }).Sum(r => r.Amount)
                + rows.Where(r => r.Type == EntryType.MovementIn).Sum(r => r.Amount)
                - rows.Where(r => r.Type is EntryType.MovementOut or EntryType.VaultDrop).Sum(r => r.Amount)
                - rows.Where(r => r is { Type: EntryType.SaleRefund, Kind: PaymentKind.Cash }).Sum(r => r.Amount);

            ExpectedCashCalculator.Totals(opening, rows).ExpectedCash.ShouldBe(expected);
        }
    }
}

public sealed class DifferencePolicyTests
{
    [Theory]
    [InlineData(-1000, 2000, false)]
    [InlineData(-2000, 2000, false)]
    [InlineData(-2001, 2000, true)]
    [InlineData(-15000, 2000, true)]
    [InlineData(0, 2000, false)]
    [InlineData(5000, 2000, true)]
    [InlineData(1, 0, true)]
    [InlineData(0, 0, false)]
    public void Out_of_tolerance_is_strictly_beyond_the_tolerance_in_either_direction(int difference, int tolerance, bool outOfTolerance) =>
        CashDifferencePolicy.IsOutOfTolerance(difference, tolerance).ShouldBe(outOfTolerance);

    [Fact]
    public void The_difference_is_counted_minus_expected() =>
        CashDifferencePolicy.Difference(249000m, 250000m).ShouldBe(-1000m);
}
