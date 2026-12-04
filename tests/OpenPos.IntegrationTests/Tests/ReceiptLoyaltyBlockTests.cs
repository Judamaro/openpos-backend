// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CLI-03 RN-8: the default receipt templates print the loyalty points, on a fresh install and, through the migration, on an upgraded one.</summary>
[Collection(ApiCollection.Name)]
public sealed class ReceiptLoyaltyBlockTests(OpenPosFixture fixture) : CheckoutTestBase(fixture)
{
    private const string Template80 = "0193a000-0000-7000-8000-000000000a80";

    private const string Template58 = "0193a000-0000-7000-8000-000000000a58";

    private const string LoyaltyBlock = "{{#has_loyalty}}\n{{#cols}}Puntos ganados|{{loyalty_earned}}{{/cols}}\n{{#cols}}Saldo de puntos|{{loyalty_balance}}{{/cols}}\n{{/has_loyalty}}\n";

    private static int Occurrences(string text, string value) => text.Split(value).Length - 1;

    private async Task<string> BodyAsync(string id) => (await ScalarAsync<string>($"SELECT body FROM sales.print_templates WHERE id = '{id}'"))!;

    private Task RunMigrationSqlAsync(string id) => ExecuteSqlAsync(OpenPos.Modules.Sales.Infrastructure.Persistence.Migrations.LoyaltyAndCoupons.SeededLoyaltyBlockSql(id));

    [Fact]
    public async Task FreshInstall_HasTheLoyaltyBlockOnceInBothTemplatesAfterTheLayawayBlock()
    {
        await CompleteSetupAsync();

        foreach (var id in new[] { Template80, Template58 })
        {
            var body = await BodyAsync(id);
            Assert.Equal(1, Occurrences(body, "{{#has_loyalty}}"));
            Assert.Equal(1, Occurrences(body, LoyaltyBlock));
            Assert.True(body.IndexOf("{{/has_layaway}}", StringComparison.Ordinal) < body.IndexOf("{{#has_loyalty}}", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task Migration_AddsTheBlockToAnUneditedTemplateOfAnEarlierInstallOnlyOnce()
    {
        await CompleteSetupAsync();
        var original = await BodyAsync(Template80);
        var earlier = original.Replace(LoyaltyBlock, string.Empty, StringComparison.Ordinal);
        Assert.NotEqual(original, earlier);
        await ExecuteSqlAsync($"UPDATE sales.print_templates SET body = $b${earlier}$b$, version = 2 WHERE id = '{Template80}'");

        await RunMigrationSqlAsync(Template80);
        await RunMigrationSqlAsync(Template80);

        Assert.Equal(original, await BodyAsync(Template80));
        Assert.Equal(3, await ScalarAsync<int>($"SELECT version FROM sales.print_templates WHERE id = '{Template80}'"));
    }

    [Fact]
    public async Task Migration_LeavesAnEditedTemplateAndAFreshOneUnchanged()
    {
        await CompleteSetupAsync();
        var original = await BodyAsync(Template58);
        var edited = original.Replace(LoyaltyBlock, string.Empty, StringComparison.Ordinal).Replace("Gracias por su compra!", "Vuelva pronto", StringComparison.Ordinal);
        await ExecuteSqlAsync($"UPDATE sales.print_templates SET body = $b${edited}$b$, version = 5 WHERE id = '{Template58}'");
        await RunMigrationSqlAsync(Template58);
        Assert.Equal(edited.Replace("{{/has_layaway}}\n", "{{/has_layaway}}\n" + LoyaltyBlock, StringComparison.Ordinal), await BodyAsync(Template58));

        var before = await ScalarAsync<long>("SELECT sum(version) FROM sales.print_templates");
        await RunMigrationSqlAsync(Template80);

        Assert.Equal(before, await ScalarAsync<long>("SELECT sum(version) FROM sales.print_templates"));
    }

    [Fact]
    public async Task Migration_KeepsATemplateWithoutTheLayawayAnchorUntouched()
    {
        await CompleteSetupAsync();
        var custom = "Mi ticket personalizado\n{{total}}\n";
        await ExecuteSqlAsync($"UPDATE sales.print_templates SET body = $b${custom}$b$, version = 7 WHERE id = '{Template80}'");

        await RunMigrationSqlAsync(Template80);

        Assert.Equal(custom, await BodyAsync(Template80));
        Assert.Equal(7, await ScalarAsync<int>($"SELECT version FROM sales.print_templates WHERE id = '{Template80}'"));
    }
}
