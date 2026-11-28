// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>The real <c>ISalesSessionSummaryQuery</c> behind the Z report (CAJ-02) and the PENDING payments of the probe.</summary>
[Collection(ApiCollection.Name)]
public sealed class SalesSessionSummaryTests(OpenPosFixture fixture) : CheckoutTestBase(fixture)
{
    [Fact]
    public async Task ZReport_WithRealSales_ShowsCountGrossDiscountsTaxesVoidsTicketsAndCashiers()
    {
        var till = await OpenTillAsync("supervisor");
        var admin = await CreateAdminClientAsync();
        var rate = await CreateTaxRateAsync(admin, "IVA", 19m);
        var profile = await CreateTaxProfileAsync(admin, "General", [IdOf(rate)], true);
        var product = await PlainProductAsync("Aceite", "11900.0000", IdOf(profile));

        var first = await AddAsync(till.Client, await NewSaleAsync(till.Client), product);
        first = await OkAsync(await TryDocumentDiscountAsync(till.Client, first, "AMOUNT", "1000", "PROMOTION"));
        var soldInCash = await CompleteAsync(till.Client, first, CashPayment("10900.0000"));
        var soldByCard = await CompleteAsync(till.Client, await SaleOfAsync(till.Client, product, "2"), CardPayment("23800.0000"));
        var voided = await CompleteAsync(till.Client, await SaleOfAsync(till.Client, product), CashPayment("11900.0000"));
        await OkAsync(await TryVoidAsync(till.Client, voided));
        await CloseSessionAsync(till.Client, till.SessionId, "110900.0000", methodCounts: new[] { new { method_id = PaymentMethodIds.Card, amount = "23800.0000" } });

        var report = await GetOkAsync(till.Client, $"/api/v1/cash-sessions/{till.SessionId}/z-report");

        var sales = report["sales"]!;
        Assert.Equal(2, sales["sales_count"]!.GetValue<int>());
        Assert.Equal(34700m, Dec(sales["gross_total"]));
        Assert.Equal(1000m, Dec(sales["discounts_total"]));
        Assert.Equal(1, sales["voids_count"]!.GetValue<int>());
        Assert.Equal(11900m, Dec(sales["voids_amount"]));
        Assert.Equal("A-00000001", sales["first_ticket_number"]!.GetValue<string>());
        Assert.Equal("A-00000003", sales["last_ticket_number"]!.GetValue<string>());
        Assert.Single(sales["taxes"]!.AsArray());
        Assert.Equal("IVA", sales["taxes"]![0]!["name"]!.GetValue<string>());
        var taxTotal = await ScalarAsync<decimal>("SELECT sum(tax_total) FROM sales.sales WHERE status = 'COMPLETED'");
        Assert.Equal(taxTotal, Dec(sales["taxes"]![0]!["tax_amount"]));
        Assert.Single(sales["sold_by_cashier"]!.AsArray());
        Assert.Equal(till.User.Id, sales["sold_by_cashier"]![0]!["cashier_id"]!.GetValue<Guid>());
        Assert.Equal(2, sales["sold_by_cashier"]![0]!["sales_count"]!.GetValue<int>());
        Assert.Equal(34700m, Dec(sales["sold_by_cashier"]![0]!["amount"]));
        Assert.Equal(110900m, Dec(report["cash"]!["expected_cash"]));
        Assert.Equal(0m, Dec(report["cash"]!["cash_difference"]));
        Assert.NotEqual(IdOf(soldInCash), IdOf(soldByCard));
    }

    [Fact]
    public async Task Close_WithRealSalesAndAWithdrawal_ComputesExpectedAndDifference()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var product = await PlainProductAsync("Televisor", "350000.0000");
        await CompleteAsync(till.Client, await SaleOfAsync(till.Client, product), CashPayment("350000.0000"));
        Assert.Equal(HttpStatusCode.Created, (await MoveAsync(till.Client, till.SessionId, "OUT", "200000.0000", "VAULT_DROP")).StatusCode);

        var closed = await CloseSessionAsync(till.Client, till.SessionId, "249000.0000");

        Assert.Equal(250000m, Dec(closed["expected_cash"]));
        Assert.Equal(-1000m, Dec(closed["cash_difference"]));
        Assert.Equal(250000m, await ExpectedViaApiAsync(admin, till.SessionId));
    }

    [Fact]
    public async Task Probe_WithAPendingPayment_CountsItAndBlocksTheClosing()
    {
        var till = await OpenTillAsync();
        var product = await PlainProductAsync("Pan", "1000.0000");
        await CompleteAsync(till.Client, await SaleOfAsync(till.Client, product), CashPayment("1000.0000"));
        Assert.Equal(0, (await WithScopeAsync(sp => sp.GetRequiredService<ISalesSessionProbe>().GetBlockingSalesAsync(till.SessionId))).PendingPayments);
        await ExecuteSqlAsync("UPDATE sales.payments SET status = 'PENDING'");

        var blocking = await WithScopeAsync(sp => sp.GetRequiredService<ISalesSessionProbe>().GetBlockingSalesAsync(till.SessionId));

        Assert.Equal(1, blocking.PendingPayments);
        Assert.True(blocking.IsBlocked);
    }

    [Fact]
    public async Task Summary_OfASessionWithoutSales_IsEmpty()
    {
        var till = await OpenTillAsync();

        var summary = await WithScopeAsync(sp => sp.GetRequiredService<ISalesSessionSummaryQuery>().GetAsync(till.SessionId));

        Assert.Equal(SalesSessionSummary.Empty.SalesCount, summary.SalesCount);
        Assert.Null(summary.FirstTicketNumber);
    }
}
