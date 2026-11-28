// SPDX-License-Identifier: AGPL-3.0-or-later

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
        Assert.Equal(expected, ExpectedCashCalculator.Totals(openingFloat, rows).ExpectedCash);

    [Fact]
    public void The_closing_scenario_of_the_spec_expects_250000()
    {
        var totals = ExpectedCashCalculator.Totals(100000m, [Row(EntryType.SalePayment, PaymentKind.Cash, 350000m), Row(EntryType.MovementOut, PaymentKind.Cash, 200000m)]);

        Assert.Equal(350000m, totals.CashSales);
        Assert.Equal(200000m, totals.MovementsOut);
        Assert.Equal(250000m, totals.ExpectedCash);
        Assert.Equal(-1000m, CashDifferencePolicy.Difference(249000m, totals.ExpectedCash));
    }

    [Fact]
    public void Cash_sold_with_change_enters_the_ledger_net_of_change()
    {
        // PAG-02: 11900 paid with a 50000 bill: the drawer grows by 11900, not by 50000.
        var entry = CashSessionEntry.ForSalePayment(Guid.NewGuid(), Guid.NewGuid(), 0, Cash, PaymentKind.Cash, 11900m, 50000m, 38100m);

        Assert.True(entry.IsSuccess);
        Assert.Equal(11900m, entry.Value.Amount);
        Assert.Equal(EntryType.SalePayment, entry.Value.Type);
    }

    [Fact]
    public void Non_cash_payments_keep_their_amount_and_ignore_tendered_data()
    {
        var entry = CashSessionEntry.ForSalePayment(Guid.NewGuid(), Guid.NewGuid(), 1, Card, PaymentKind.Card, 15700m, null, 0m);

        Assert.Equal(15700m, entry.Value.Amount);
        Assert.Equal(PaymentKind.Card, entry.Value.KindSnapshot);
    }

    [Fact]
    public void A_cash_payment_whose_tendered_does_not_cover_the_change_is_rejected()
    {
        var entry = CashSessionEntry.ForSalePayment(Guid.NewGuid(), Guid.NewGuid(), 0, Cash, PaymentKind.Cash, 1000m, 1000m, 1000m);

        Assert.True(entry.IsFailure);
        Assert.Equal("TENDERED_LESS_THAN_AMOUNT", entry.Error.Code);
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

        Assert.Equal(2, byMethod.Count);
        Assert.Equal(15000m, byMethod.Single(item => item.MethodId == Card).Expected);
        Assert.Equal(99000m, byMethod.Single(item => item.MethodId == Transfer).Expected);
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
                + rows.Where(row => row is { Type: EntryType.SalePayment, Kind: PaymentKind.Cash }).Sum(row => row.Amount)
                + rows.Where(row => row.Type == EntryType.MovementIn).Sum(row => row.Amount)
                - rows.Where(row => row.Type is EntryType.MovementOut or EntryType.VaultDrop).Sum(row => row.Amount)
                - rows.Where(row => row is { Type: EntryType.SaleRefund, Kind: PaymentKind.Cash }).Sum(row => row.Amount);

            Assert.Equal(expected, ExpectedCashCalculator.Totals(opening, rows).ExpectedCash);
        }
    }
}
