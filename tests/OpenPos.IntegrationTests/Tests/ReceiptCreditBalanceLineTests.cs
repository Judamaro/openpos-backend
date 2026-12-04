// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CLI-04 RN-7: the default receipt templates print "Saldo pendiente", on a fresh install and, through the migration, on an upgraded one.</summary>
[Collection(ApiCollection.Name)]
public sealed class ReceiptCreditBalanceLineTests(OpenPosFixture fixture) : CheckoutTestBase(fixture)
{
    private const string Template80 = "0193a000-0000-7000-8000-000000000a80";

    private const string Template58 = "0193a000-0000-7000-8000-000000000a58";

    private const string Line = "Saldo pendiente";

    private const string CreditBlock = "{{#has_credit_balance}}\n{{#cols}}Saldo pendiente|{{credit_balance}}{{/cols}}\n{{/has_credit_balance}}\n";

    private static int Occurrences(string text, string value) => text.Split(value).Length - 1;

    private async Task<string> BodyAsync(string id) => (await ScalarAsync<string>($"SELECT body FROM sales.print_templates WHERE id = '{id}'"))!;

    private Task RunMigrationSqlAsync(string id) => ExecuteSqlAsync(OpenPos.Modules.Sales.Infrastructure.Persistence.Migrations.ReceiptCreditBalanceLine.SeededCreditBalanceLineSql(id));

    [Fact]
    public async Task FreshInstall_PrintsTheCreditBalanceLineOnceInBothTemplatesAndOnTheReceipt()
    {
        Assert.Equal(1, Occurrences(await BodyAsync(Template80), Line));
        Assert.Equal(1, Occurrences(await BodyAsync(Template58), Line));
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var method = IdOf(await CreatedAsync(admin, "/api/v1/payment-methods", new { code = "fiado", name = "Fiado", kind = "STORE_CREDIT", requires_reference = false, sort_order = 9 }));
        var customer = await CreatedAsync(admin, "/api/v1/customers", new { full_name = "Ana Perez", type = "PERSON" });
        var customerId = IdOf(customer);
        await OkAsync(await SendVersionedAsync(admin, HttpMethod.Put, $"/api/v1/customers/{customerId}/credit", customer["version"]!.GetValue<int>(), new { enabled = true, limit = "500000.0000" }));
        var product = await PlainProductAsync("Mercado", "150000.0000");
        var sale = await AddAsync(till.Client, await NewSaleAsync(till.Client, extra: new { customer_id = customerId }), product);
        var done = await CompleteAsync(till.Client, sale, new { id = Guid.CreateVersion7(), method_id = method, amount = "150000.0000" });

        var text = await (await GetAsync(till.Client, $"/api/v1/sales/{IdOf(done)}/receipt?format=text")).Content.ReadAsStringAsync();

        Assert.Equal(1, Occurrences(text, Line));
        Assert.Contains("150.000", text[text.IndexOf(Line, StringComparison.Ordinal)..]);
    }

    [Fact]
    public async Task Migration_AddsTheLineToAnUneditedTemplateOfAnEarlierInstallOnlyOnce()
    {
        await CompleteSetupAsync();
        var original = await BodyAsync(Template80);
        var earlier = original.Replace(CreditBlock, string.Empty, StringComparison.Ordinal);
        Assert.NotEqual(original, earlier);
        await ExecuteSqlAsync($"UPDATE sales.print_templates SET body = $b${earlier}$b$, version = 2 WHERE id = '{Template80}'");

        await RunMigrationSqlAsync(Template80);
        await RunMigrationSqlAsync(Template80);

        Assert.Equal(original, await BodyAsync(Template80));
        Assert.Equal(3, await ScalarAsync<int>($"SELECT version FROM sales.print_templates WHERE id = '{Template80}'"));
    }

    [Fact]
    public async Task Migration_LeavesAnEditedTemplateUnchanged()
    {
        await CompleteSetupAsync();
        var original = await BodyAsync(Template58);
        var earlier = original.Replace(CreditBlock, string.Empty, StringComparison.Ordinal);

        // A body that lost the seeded change block (the anchor) is left alone, whatever its version.
        var withoutChangeBlock = earlier.Replace("{{#has_change}}\n{{#cols}}Cambio|{{change_total}}{{/cols}}\n{{/has_change}}\n", string.Empty, StringComparison.Ordinal);
        Assert.NotEqual(earlier, withoutChangeBlock);
        await ExecuteSqlAsync($"UPDATE sales.print_templates SET body = $b${withoutChangeBlock}$b$, version = 2 WHERE id = '{Template58}'");
        await RunMigrationSqlAsync(Template58);
        Assert.Equal(withoutChangeBlock, await BodyAsync(Template58));
        Assert.Equal(2, await ScalarAsync<int>($"SELECT version FROM sales.print_templates WHERE id = '{Template58}'"));

        // A body that already has the credit line (has_credit_balance) is left alone even with the anchor present.
        var already = earlier + "{{#has_credit_balance}}custom{{/has_credit_balance}}\n";
        await ExecuteSqlAsync($"UPDATE sales.print_templates SET body = $b${already}$b$, version = 3 WHERE id = '{Template58}'");
        await RunMigrationSqlAsync(Template58);
        Assert.Equal(already, await BodyAsync(Template58));
        Assert.Equal(3, await ScalarAsync<int>($"SELECT version FROM sales.print_templates WHERE id = '{Template58}'"));
    }
}
