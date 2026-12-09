// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>OFF-04 RN-2: the report facts of an offline sale use the day it was issued, not the day it was synchronized.</summary>
[Collection(ApiCollection.Name)]
public sealed class OfflineSaleDatingTests(OpenPosFixture fixture) : SyncTestBase(fixture)
{
    private Task ProcessOutboxAsync() => WithScopeAsync(sp => sp.GetRequiredService<IOutboxProcessor>().ProcessPendingAsync());

    private async Task<JsonNode> SalesByDayAsync(HttpClient admin, DateOnly from, DateOnly to, string basis = "sale_date") =>
        await OkAsync(await admin.GetAsync($"/api/v1/reports/sales?from={from:yyyy-MM-dd}&to={to:yyyy-MM-dd}&group_by=day&metrics=sales_count,total,voids_count&basis={basis}"));

    private static int CountOn(JsonNode report, DateOnly day) =>
        report["data"]!.AsArray().SingleOrDefault(row => row!["day"]!.GetValue<string>() == day.ToString("yyyy-MM-dd"))?["sales_count"]!.GetValue<int>() ?? 0;

    private async Task<(Rig Rig, Guid SaleId, DateOnly IssuedDay, DateOnly Today)> LateSaleAsync()
    {
        var rig = await NewRigAsync();
        var settings = await WithScopeAsync(sp => sp.GetRequiredService<IBusinessSettingsReader>().GetAsync());
        var calendar = BusinessCalendar.For(settings!.Timezone);
        var issued = DateTimeOffset.UtcNow.AddDays(-3);
        var saleId = Guid.NewGuid();

        await PushAsync(rig, Op(OpIdAt(issued), "sale.completed_offline", SaleDoc(rig, saleId, "OFF-D-1", [SaleLine(rig.Product, 3500m, 1m)], 3500m), issued));
        await ProcessOutboxAsync();

        return (rig, saleId, calendar.DayOf(issued), calendar.DayOf(DateTimeOffset.UtcNow));
    }

    [Fact]
    public async Task ASaleSynchronizedThreeDaysLate_CountsOnTheDayItWasIssued_AndNotOnTheDayItArrived()
    {
        var (_, _, issuedDay, today) = await LateSaleAsync();
        var admin = await CreateAdminClientAsync();

        var report = await SalesByDayAsync(admin, issuedDay, today);

        Assert.Equal(1, CountOn(report, issuedDay));
        Assert.Equal(0, CountOn(report, today));
        Assert.Equal("3500.0000", report["totals"]!["total"]!.GetValue<string>());
        var payments = await OkAsync(await admin.GetAsync($"/api/v1/reports/payments?from={issuedDay:yyyy-MM-dd}&to={issuedDay:yyyy-MM-dd}&group_by=day&metrics=amount"));
        Assert.Equal("3500.0000", payments["totals"]!["amount"]!.GetValue<string>());
        var todayPayments = await OkAsync(await admin.GetAsync($"/api/v1/reports/payments?from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}&metrics=amount"));
        Assert.Equal("0.0000", todayPayments["totals"]!["amount"]!.GetValue<string>());
    }

    [Fact]
    public async Task TheRebuildOfTheFacts_AgreesWithWhatTheEventLeftOnTheIssuedDay()
    {
        var (_, _, issuedDay, today) = await LateSaleAsync();

        var verification = await WithScopeAsync(sp => sp.GetRequiredService<FactsRebuilder>().VerifyAsync(issuedDay.AddDays(-1), today, repair: false));

        Assert.True(verification.IsSuccess);
        Assert.Equal(0, verification.Value.Mismatches);
        Assert.Equal(1, verification.Value.SalesChecked);
    }

    [Fact]
    public async Task VoidingAnOfflineSale_SubtractsItOnTheIssuedDayWithTheSaleDateBasis_AndOnTheVoidDayWithTheAccountingBasis()
    {
        var (_, saleId, issuedDay, today) = await LateSaleAsync();
        var admin = await CreateAdminClientAsync();

        await OkAsync(await TryVoidAsync(admin, new JsonObject { ["id"] = saleId }));
        await ProcessOutboxAsync();

        var bySaleDate = await SalesByDayAsync(admin, issuedDay, today);
        var byAccounting = await SalesByDayAsync(admin, issuedDay, today, "accounting_date");
        Assert.Equal("0.0000", bySaleDate["totals"]!["total"]!.GetValue<string>());
        Assert.Equal(0, CountOn(bySaleDate, issuedDay));
        Assert.Equal(1, CountOn(byAccounting, issuedDay));
        Assert.Equal(-1, CountOn(byAccounting, today));
        var verification = await WithScopeAsync(sp => sp.GetRequiredService<FactsRebuilder>().VerifyAsync(issuedDay.AddDays(-1), today, repair: false));
        Assert.Equal(0, verification.Value.Mismatches);
    }
}
