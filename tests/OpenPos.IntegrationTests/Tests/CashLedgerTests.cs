// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>The cash ledger Sales writes through <see cref="ICashLedger"/>: change, idempotency, refunds into the current session, atomicity.</summary>
public sealed class CashLedgerTests(OpenPosFixture fixture) : CashTestBase(fixture)
{
    private async Task<(CashierSession Cashier, Guid SessionId, HttpClient Admin)> OpenFreshAsync()
    {
        var cashier = await CreateCashierClientAsync();
        var admin = await CreateAdminClientAsync();
        return (cashier, IdOf(await OpenAsync(cashier.Client, cashier.RegisterId)), admin);
    }

    [Fact]
    public async Task Cash_enters_the_drawer_net_of_change()
    {
        var (_, id, admin) = await OpenFreshAsync();

        // 11,900 paid with a 50,000 bill: 38,100 of change goes back, so the drawer grows by 11,900 (PAG-02 RN-2).
        await SellAsync(id, 11900m, tendered: 50000m, change: 38100m);

        Assert.Equal(111900m, (await ExpectedViaApiAsync(admin, id)));
        Assert.Equal(11900m, (await ScalarAsync<decimal>("SELECT amount FROM cash.cash_session_entries WHERE session_id = @s AND type = 'SALE_PAYMENT'", ("s", id))));
    }

    [Fact]
    public async Task A_mixed_payment_affects_the_cash_only_with_its_cash_part()
    {
        var (_, id, admin) = await OpenFreshAsync();

        var result = await WithLedgerAsync(ledger => ledger.RecordSalePaymentsAsync(
            id,
            Guid.CreateVersion7(),
            [
                new SalePaymentEntry(PaymentMethodIds.Cash, PaymentMethodKind.Cash, 20000m, 20000m, 0m),
                new SalePaymentEntry(PaymentMethodIds.Card, PaymentMethodKind.Card, 15700m),
            ]));

        Assert.True(result.IsSuccess);
        Assert.Equal(120000m, (await ExpectedViaApiAsync(admin, id)));
        var card = (await GetSessionAsync(admin, id))["method_totals"]!.AsArray().Single(node => node!["code"]!.GetValue<string>() == "card")!;
        Assert.Equal(15700m, Dec(card["expected_amount"]));
        Assert.Equal(2, (await LedgerCountAsync(id, "SALE_PAYMENT")));
    }

    [Fact]
    public async Task Recording_the_same_sale_twice_does_not_duplicate_the_payments()
    {
        var (_, id, admin) = await OpenFreshAsync();
        var sale = Guid.CreateVersion7();

        await SellAsync(id, 20000m, saleId: sale);
        await SellAsync(id, 20000m, saleId: sale);
        var concurrent = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => WithLedgerAsync(ledger => ledger.RecordSalePaymentsAsync(id, sale, [new SalePaymentEntry(PaymentMethodIds.Cash, PaymentMethodKind.Cash, 20000m)]))));

        Assert.Equal(1, (await LedgerCountAsync(id, "SALE_PAYMENT")));
        Assert.Equal(120000m, (await ExpectedViaApiAsync(admin, id)));
        Assert.True((concurrent.Count(outcome => outcome.IsSuccess)) >= 1);
    }

    [Fact]
    public async Task A_cash_payment_that_does_not_cover_its_change_is_rejected_and_nothing_is_recorded()
    {
        var (_, id, _) = await OpenFreshAsync();

        var result = await WithLedgerAsync(ledger => ledger.RecordSalePaymentsAsync(id, Guid.CreateVersion7(), [new SalePaymentEntry(PaymentMethodIds.Cash, PaymentMethodKind.Cash, 1000m, 1000m, 1000m)]));

        Assert.True(result.IsFailure);
        Assert.Equal("TENDERED_LESS_THAN_AMOUNT", result.Error.Code);
        Assert.Equal(0, (await LedgerCountAsync(id)));
    }

    [Fact]
    public async Task The_ledger_joins_the_callers_transaction_and_rolls_back_with_it()
    {
        var (_, id, _) = await OpenFreshAsync();

        await WithScopeAsync(async sp =>
        {
            await using var transaction = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            Assert.True((await sp.GetRequiredService<ICashLedger>().RecordSalePaymentsAsync(id, Guid.CreateVersion7(), [new SalePaymentEntry(PaymentMethodIds.Cash, PaymentMethodKind.Cash, 5000m)])).IsSuccess);
            await transaction.RollbackAsync();
        });

        Assert.Equal(0, (await LedgerCountAsync(id)));
        Assert.False((await TransactionIsOpenAsync()));
    }

    [Fact]
    public async Task A_session_that_does_not_exist_is_NO_OPEN_CASH_SESSION()
    {
        await CompleteSetupAsync();

        var result = await WithLedgerAsync(ledger => ledger.RecordSalePaymentsAsync(Guid.CreateVersion7(), Guid.CreateVersion7(), [new SalePaymentEntry(PaymentMethodIds.Cash, PaymentMethodKind.Cash, 1000m)]));

        Assert.Equal("NO_OPEN_CASH_SESSION", result.Error.Code);
    }

    // ----- voids (POS-06 RN-3) ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_void_of_a_sale_of_the_open_session_lowers_the_expected_cash()
    {
        var (_, id, admin) = await OpenFreshAsync();
        var sale = Guid.CreateVersion7();
        await SellAsync(id, 7000m, saleId: sale);

        var refund = await WithLedgerAsync(ledger => ledger.RecordSaleRefundAsync(id, sale, [new SaleRefundEntry(PaymentMethodIds.Cash, PaymentMethodKind.Cash, 7000m)]));

        Assert.True(refund.IsSuccess);
        Assert.Equal(100000m, (await ExpectedViaApiAsync(admin, id)));
        Assert.Equal(1, (await LedgerCountAsync(id, "SALE_REFUND")));
    }

    [Fact]
    public async Task A_void_of_a_sale_of_a_closed_session_is_recorded_as_an_outflow_of_the_current_session()
    {
        var (cashier, first, admin) = await OpenFreshAsync();
        var sale = Guid.CreateVersion7();
        await SellAsync(first, 30000m, saleId: sale);
        await SellByCardAsync(first, 10000m, saleId: Guid.CreateVersion7());
        await CloseSessionAsync(cashier.Client, first, counted: "130000.0000", floatLeft: "130000.0000");
        var second = IdOf(await OpenAsync(cashier.Client, cashier.RegisterId, "130000.0000"));
        var closedExpected = Dec((await GetSessionAsync(admin, first))["expected_cash"]);

        var refund = await WithLedgerAsync(ledger => ledger.RecordSaleRefundAsync(second, sale, [new SaleRefundEntry(PaymentMethodIds.Cash, PaymentMethodKind.Cash, 30000m)]));
        var cardRefund = await WithLedgerAsync(ledger => ledger.RecordSaleRefundAsync(second, Guid.CreateVersion7(), [new SaleRefundEntry(PaymentMethodIds.Card, PaymentMethodKind.Card, 4000m)]));

        Assert.True(refund.IsSuccess);
        Assert.True(cardRefund.IsSuccess);
        Assert.Equal(100000m, (await ExpectedViaApiAsync(admin, second)));
        Assert.True(closedExpected == (Dec((await GetSessionAsync(admin, first))["expected_cash"])), "the closed session is untouched");
        Assert.Equal(0, (await LedgerCountAsync(first, "SALE_REFUND")));
        var card = (await GetSessionAsync(admin, second))["method_totals"]!.AsArray().Single(node => node!["code"]!.GetValue<string>() == "card")!;
        Assert.Equal(-4000m, Dec(card["expected_amount"]));
    }

    [Fact]
    public async Task Refunds_are_idempotent_per_sale_and_need_an_open_session()
    {
        var (cashier, id, admin) = await OpenFreshAsync();
        var sale = Guid.CreateVersion7();
        await SellAsync(id, 9000m, saleId: sale);
        var entries = new[] { new SaleRefundEntry(PaymentMethodIds.Cash, PaymentMethodKind.Cash, 9000m) };

        Assert.True((await WithLedgerAsync(ledger => ledger.RecordSaleRefundAsync(id, sale, entries))).IsSuccess);
        Assert.True((await WithLedgerAsync(ledger => ledger.RecordSaleRefundAsync(id, sale, entries))).IsSuccess);

        Assert.Equal(1, (await LedgerCountAsync(id, "SALE_REFUND")));
        Assert.Equal(100000m, (await ExpectedViaApiAsync(admin, id)));

        await StartClosingAsync(cashier.Client, id);
        Assert.Equal("CASH_SESSION_CLOSED", (await WithLedgerAsync(ledger => ledger.RecordSaleRefundAsync(id, Guid.CreateVersion7(), entries))).Error.Code);
        Assert.Equal("NO_OPEN_CASH_SESSION", (await WithLedgerAsync(ledger => ledger.RecordSaleRefundAsync(Guid.CreateVersion7(), Guid.CreateVersion7(), entries))).Error.Code);
        Assert.True((await WithLedgerAsync(ledger => ledger.RecordSaleRefundAsync(id, Guid.CreateVersion7(), [new SaleRefundEntry(PaymentMethodIds.Cash, PaymentMethodKind.Cash, 0m)]))).IsFailure);
    }

    [Fact]
    public async Task The_ledger_cannot_be_rewritten_by_the_application_role_and_has_a_unique_line_per_sale()
    {
        var (_, id, _) = await OpenFreshAsync();
        var sale = Guid.CreateVersion7();
        await SellAsync(id, 1000m, saleId: sale);

        var duplicate = async () => await ExecuteSqlAsync(
            """
            INSERT INTO cash.cash_session_entries (id, session_id, type, payment_method_id, kind_snapshot, amount, source_type, source_id, seq, created_at, updated_at)
            VALUES (gen_random_uuid(), @s, 'SALE_PAYMENT', @m, 'CASH', 1000, 'SALE', @sale, 0, now(), now())
            """,
            ("s", id),
            ("m", PaymentMethodIds.Cash),
            ("sale", sale));

        Assert.Equal(Npgsql.PostgresErrorCodes.UniqueViolation, (await Assert.ThrowsAsync<Npgsql.PostgresException>(duplicate)).SqlState);
        Assert.False((await ScalarAsync<bool>("SELECT has_table_privilege('openpos_app', 'cash.cash_session_entries', 'UPDATE')")));
    }
}
