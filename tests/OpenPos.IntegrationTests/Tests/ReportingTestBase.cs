// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>Helpers of the F6 tests: real sales through the till, crafted sale events, the outbox consumers, report calls and fact seeding.</summary>
public abstract class ReportingTestBase(OpenPosFixture fixture) : CheckoutTestBase(fixture)
{
    protected static readonly Guid MethodCash = PaymentMethodIds.Cash;

    protected static string Money(decimal value, int decimals) => value.ToString("F" + decimals, System.Globalization.CultureInfo.InvariantCulture);

    protected DashboardCache DashboardCacheOfHost => Services.GetRequiredService<DashboardCache>();

    /// <summary>A completed cash sale of one plain product through the till, optionally for a customer.</summary>
    protected async Task<JsonNode> CashSaleAsync(Till till, Product product, decimal price, decimal quantity = 1m, Guid? customerId = null)
    {
        var sale = await NewSaleAsync(till.Client, extra: customerId is null ? new { } : new { customer_id = customerId });
        sale = await AddAsync(till.Client, sale, product, Money(quantity, 3));
        return await CompleteAsync(till.Client, sale, CashPayment(Money(price * quantity, 4)));
    }

    protected Task<int> ProcessOutboxAsync() => WithScopeAsync(sp => sp.GetRequiredService<IOutboxProcessor>().ProcessPendingAsync());

    protected Task PublishAsync<TEvent>(TEvent payload, Guid? branchId = null)
        where TEvent : IIntegrationEvent =>
        WithScopeAsync(async sp =>
        {
            await using var transaction = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            await sp.GetRequiredService<IEventBus>().PublishAsync(payload, branchId);
            await transaction.CommitAsync();
        });

    /// <summary>A sale.completed payload with one line and one cash payment, no taxes.</summary>
    protected static SaleCompleted CompletedEvent(
        Guid branch,
        Guid register,
        Guid cashier,
        DateTimeOffset at,
        decimal net,
        Guid? customer = null,
        Guid? variant = null,
        decimal quantity = 1m,
        Guid? method = null,
        string methodName = "Efectivo") =>
        new(
            Guid.NewGuid(),
            "T-" + Guid.NewGuid().ToString("N")[..6],
            branch,
            register,
            Guid.NewGuid(),
            Guid.NewGuid(),
            cashier,
            customer ?? CustomerIds.ConsumidorFinal,
            "COP",
            false,
            net,
            0m,
            0m,
            net,
            0m,
            net,
            0m,
            false,
            at,
            at,
            [new SaleCompletedLine(Guid.NewGuid(), 1, variant ?? Guid.NewGuid(), "SKU-X", "Producto X", quantity, net / quantity, 100m, net, 0m, 0m, net, 0m, net, [])],
            [],
            [new SaleCompletedPayment(Guid.NewGuid(), method ?? MethodCash, "CASH", methodName, "CASH", net, net, 0m, null, "CAPTURED")]);

    protected static SaleVoided VoidedEvent(SaleCompleted sale, DateTimeOffset at) =>
        new(
            sale.SaleId,
            sale.TicketNumber,
            sale.BranchId,
            sale.RegisterId,
            sale.CashSessionId,
            null,
            sale.CashierId,
            sale.CustomerId,
            sale.Currency,
            sale.Subtotal,
            sale.DiscountTotal,
            sale.TaxTotal,
            sale.Total,
            "TYPING_ERROR",
            null,
            sale.CashierId,
            null,
            sale.CompletedAt,
            at,
            sale.Lines,
            [],
            [.. sale.Payments.Select(payment => payment with { Status = "REFUNDED" })]);

    protected async Task<JsonNode> ReportAsync(HttpClient client, string path) => await OkAsync(await GetAsync(client, "/api/v1/reports/" + path));

    protected static decimal Dec4(JsonNode? node) => decimal.Parse(node!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture);

    protected static JsonNode Row(JsonNode report, string dimension, string value) =>
        report["data"]!.AsArray().Single(row => row![dimension]!.GetValue<string>() == value)!;

    protected async Task<DateOnly> TodayAsync()
    {
        var settings = await WithScopeAsync(sp => sp.GetRequiredService<IBusinessSettingsReader>().GetAsync());
        return BusinessCalendar.For(settings!.Timezone).DayOf(DateTimeOffset.UtcNow);
    }

    protected async Task SeedSalesFactAsync(Guid branch, DateOnly date, decimal net, decimal total, int salesCount = 1)
    {
        await ExecuteSqlAsync(
            """
            INSERT INTO reporting.sales_daily_facts (date, branch_id, register_id, cashier_id, variant_id, category_id, units, gross, discounts, net, tax, total, cost, sales_count, category_sales_count, variant_sales_count)
            VALUES (@date, @branch, @register, @cashier, @variant, @category, 1, @net, 0, @net, 0, @total, 0, @salesCount, @salesCount, @salesCount)
            """,
            ("date", date),
            ("branch", branch),
            ("register", Guid.NewGuid()),
            ("cashier", Guid.NewGuid()),
            ("variant", Guid.NewGuid()),
            ("category", Guid.Empty),
            ("net", net),
            ("total", total),
            ("salesCount", salesCount));
    }

    /// <summary>Makes every export above <paramref name="rows"/> rows an asynchronous job (-1: all of them) until the returned value is disposed.</summary>
    protected IDisposable LowerSyncExportLimit(int rows = -1)
    {
        var options = Services.GetRequiredService<IOptions<ReportingOptions>>().Value;
        var previous = options.SyncExportMaxRows;
        options.SyncExportMaxRows = rows;
        return new Restore(() => options.SyncExportMaxRows = previous);
    }

    /// <summary>Removes <paramref name="permission"/> from the roles of a user created by <c>CreateAuthenticatedClient</c>.</summary>
    protected Task RevokePermissionAsync(Guid userId, string permission) =>
        ExecuteSqlAsync(
            "DELETE FROM identity.role_permissions WHERE permission_code = @code AND role_id IN (SELECT role_id FROM identity.user_roles WHERE user_id = @user)",
            ("code", permission),
            ("user", userId));

    private sealed class Restore(Action action) : IDisposable
    {
        public void Dispose() => action();
    }

    /// <summary>A client whose only role (with <paramref name="permissions"/>) is assigned to <paramref name="branchId"/>, signed in at that branch.</summary>
    protected HttpClient CreateBranchClient(Guid branchId, params string[] permissions)
    {
        var userId = Guid.CreateVersion7();
        CreateAuthenticatedClient(userId, permissions);
        ExecuteSqlAsync("UPDATE identity.user_roles SET branch_id = @branch WHERE user_id = @user", ("branch", branchId), ("user", userId)).GetAwaiter().GetResult();
        var token = Services.GetRequiredService<JwtTokenService>().Issue(new AccessTokenSubject(userId, BranchId: branchId, TerminalId: null, RegisterId: null, SessionId: Guid.CreateVersion7(), PermVersion: 1));
        var client = NewClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
        return client;
    }
}
