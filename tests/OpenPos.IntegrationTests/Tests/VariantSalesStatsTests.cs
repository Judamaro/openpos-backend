// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CAT-04 RN-3: <c>variant_sales_stats.units_30d</c> follows sale.completed / sale.voided through the daily counters.</summary>
[Collection(ApiCollection.Name)]
public sealed class VariantSalesStatsTests(OpenPosFixture fixture) : ReportingTestBase(fixture)
{
    private Task<decimal> Units30dAsync(Guid variantId) =>
        ScalarAsync<decimal>("SELECT coalesce((SELECT units_30d FROM catalog.variant_sales_stats WHERE variant_id = @v), 0)", ("v", variantId));

    [Fact]
    public async Task Units30d_FollowsCompletedAndVoidedSales()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var product = await PlainProductAsync("Café", "1000.0000");
        await CashSaleAsync(till, product, 1000m, 3m);
        var voided = await CashSaleAsync(till, product, 1000m, 2m);
        await ProcessOutboxAsync();
        Assert.Equal(5m, await Units30dAsync(product.VariantId));

        await OkAsync(await TryVoidAsync(admin, voided));
        await ProcessOutboxAsync();

        Assert.Equal(3m, await Units30dAsync(product.VariantId));
        Assert.Equal(1, await CountAsync("catalog.variant_daily_sales"));
    }

    [Fact]
    public async Task Units30d_OnlyCountsTheLastThirtyDays()
    {
        var setup = await CompleteSetupAsync();
        var variant = Guid.NewGuid();
        var cashier = Guid.NewGuid();
        await PublishAsync(CompletedEvent(setup.BranchId, setup.RegisterId, cashier, DateTimeOffset.UtcNow.AddDays(-40), 1000m, variant: variant, quantity: 7m), setup.BranchId);
        await PublishAsync(CompletedEvent(setup.BranchId, setup.RegisterId, cashier, DateTimeOffset.UtcNow.AddDays(-29), 1000m, variant: variant, quantity: 2m), setup.BranchId);
        await PublishAsync(CompletedEvent(setup.BranchId, setup.RegisterId, cashier, DateTimeOffset.UtcNow, 1000m, variant: variant, quantity: 1m), setup.BranchId);

        await ProcessOutboxAsync();

        Assert.Equal(3m, await Units30dAsync(variant));
    }

    [Fact]
    public async Task RefreshJob_DecaysVariantsThatStoppedSelling()
    {
        var setup = await CompleteSetupAsync();
        var variant = Guid.NewGuid();
        await PublishAsync(CompletedEvent(setup.BranchId, setup.RegisterId, Guid.NewGuid(), DateTimeOffset.UtcNow.AddDays(-5), 1000m, variant: variant, quantity: 4m), setup.BranchId);
        await ProcessOutboxAsync();
        Assert.Equal(4m, await Units30dAsync(variant));
        await ExecuteSqlAsync("UPDATE catalog.variant_daily_sales SET day = day - 40");

        await WithScopeAsync(sp => sp.GetServices<IScheduledJob>().Single(job => job.Name == "catalog.variant-sales-refresh").ExecuteAsync(CancellationToken.None));

        Assert.Equal(0m, await Units30dAsync(variant));
    }
}
