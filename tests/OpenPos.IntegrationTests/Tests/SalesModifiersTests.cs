// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CAT-05: modifiers as sale sub-lines, their stock consumption, receipt, split, void and facts.</summary>
[Collection(ApiCollection.Name)]
public sealed class SalesModifiersTests(OpenPosFixture fixture) : ModifiersTestBase(fixture)
{
    private static JsonNode[] SubLines(JsonNode sale) => [.. sale["lines"]!.AsArray().Where(node => node!["is_modifier"]!.GetValue<bool>()).Select(node => node!)];

    private static JsonNode MainLine(JsonNode sale) => sale["lines"]!.AsArray().Single(node => !node!["is_modifier"]!.GetValue<bool>())!;

    [Fact]
    public async Task A_line_with_modifiers_creates_sub_lines_that_follow_the_parent()
    {
        var scenario = await BurgerScenarioAsync();

        var sale = await SaleWithModifiersAsync(scenario, "2", scenario.ExtraCheese, scenario.NoOnion);

        var parent = MainLine(sale);
        var subs = SubLines(sale);
        Assert.Equal(2, subs.Length);
        Assert.All(subs, sub => Assert.Equal(IdOf(parent), sub["parent_line_id"]!.GetValue<Guid>()));
        Assert.All(subs, sub => Assert.Equal("2.000", sub["quantity"]!.GetValue<string>()));
        var cheese = subs.Single(sub => sub["modifier_option_id"]!.GetValue<Guid>() == scenario.ExtraCheese);
        Assert.Equal(2000m, Dec(cheese["unit_price"]));
        Assert.Equal(4000m, Dec(cheese["total"]));
        Assert.Equal(0m, Dec(subs.Single(sub => sub["modifier_option_id"]!.GetValue<Guid>() == scenario.NoOnion)["total"]));
        Assert.Equal(36000m + 4000m, Dec(sale["total"]));

        // The quantity of the parent propagates; deleting it removes them.
        var changed = await OkAsync(await TryPatchLineAsync(scenario.Till.Client, sale, IdOf(parent), new { quantity = "3" }));
        Assert.All(SubLines(changed), sub => Assert.Equal("3.000", sub["quantity"]!.GetValue<string>()));
        Assert.Equal(54000m + 6000m, Dec(changed["total"]));
        var removed = await OkAsync(await SendVersionedAsync(scenario.Till.Client, HttpMethod.Delete, $"/api/v1/sales/{IdOf(changed)}/lines/{IdOf(parent)}", VersionOf(changed)));
        Assert.Empty(removed["lines"]!.AsArray());
    }

    [Fact]
    public async Task Sub_lines_cannot_be_changed_directly()
    {
        var scenario = await BurgerScenarioAsync();
        var sale = await SaleWithModifiersAsync(scenario, "1", scenario.ExtraCheese);
        var sub = IdOf(SubLines(sale).Single());
        var client = scenario.Till.Client;

        Assert.Equal("LINE_IS_MODIFIER", await CodeOf(await TryPatchLineAsync(client, sale, sub, new { quantity = "5" })));
        Assert.Equal("LINE_IS_MODIFIER", await CodeOf(await SendVersionedAsync(client, HttpMethod.Delete, $"/api/v1/sales/{IdOf(sale)}/lines/{sub}", VersionOf(sale))));
        Assert.Equal("LINE_IS_MODIFIER", await CodeOf(await TryLineDiscountAsync(client, sale, sub, "PERCENT", "10")));
    }

    [Fact]
    public async Task Modifiers_are_validated_by_group()
    {
        var scenario = await BurgerScenarioAsync();
        var client = scenario.Till.Client;
        var term = await CreateGroupAsync(scenario.Admin, "Término", 1, 1, Option("Medio", "0.0000"), Option("Tres cuartos", "0.0000"));
        await AssignAsync(scenario.Admin, scenario.Product, scenario.Extras, term);
        var medio = OptionId(term, "Medio");
        var tres = OptionId(term, "Tres cuartos");
        var sale = await NewSaleAsync(client);
        var variant = VariantOf(scenario.Product);

        // Required group without choice.
        var missing = await AddWithModifiersAsync(client, sale, variant, "1", scenario.ExtraCheese);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "MODIFIERS_INVALID"), (missing.StatusCode, await CodeOf(missing)));
        Assert.Contains("Término", (await missing.Content.ReadAsStringAsync()));
        // Above the maximum of the group.
        var tooMany = await AddWithModifiersAsync(client, sale, variant, "1", medio, tres);
        Assert.Equal("MODIFIERS_INVALID", await CodeOf(tooMany));
        // Option of a group the product does not have.
        var other = await CreateGroupAsync(scenario.Admin, "Ajeno", 0, 1, Option("Z", "100.0000"));
        var foreign = await AddWithModifiersAsync(client, sale, variant, "1", medio, OptionId(other, "Z"));
        Assert.Equal("MODIFIERS_INVALID", await CodeOf(foreign));
        // Repeated option and unknown option.
        Assert.Equal("MODIFIERS_INVALID", await CodeOf(await AddWithModifiersAsync(client, sale, variant, "1", medio, scenario.NoOnion, scenario.NoOnion)));
        Assert.Equal("MODIFIERS_INVALID", await CodeOf(await AddWithModifiersAsync(client, sale, variant, "1", medio, Guid.NewGuid())));
        // Modifiers on a product without groups.
        var plain = await PlainProductAsync("Gaseosa", "3000.0000");
        Assert.Equal("MODIFIERS_INVALID", await CodeOf(await AddWithModifiersAsync(client, sale, plain.VariantId, "1", medio)));

        var ok = await OkAsync(await AddWithModifiersAsync(client, sale, variant, "1", medio, scenario.Bacon));
        Assert.Equal(2, SubLines(ok).Length);
        Assert.Equal(18000m + 3000m, Dec(ok["total"]));
        Assert.Equal(0, await CountAsync("sales.sale_lines", $"sale_id = '{IdOf(sale)}' AND is_modifier AND parent_line_id IS NULL"));
    }

    [Fact]
    public async Task Pricing_preview_includes_the_sub_lines()
    {
        var scenario = await BurgerScenarioAsync();

        var response = await scenario.Till.Client.PostAsJsonAsync(
            "/api/v1/pricing/preview",
            new { lines = new[] { new { variant_id = VariantOf(scenario.Product), quantity = "2", modifiers = new[] { scenario.ExtraCheese } } } },
            Json);

        var preview = await OkAsync(response);
        Assert.Equal(40000m, Dec(preview["total"]));
        Assert.Equal(1, preview["lines"]!.AsArray().Count(node => node!["is_modifier"]!.GetValue<bool>()));
        var bad = await scenario.Till.Client.PostAsJsonAsync("/api/v1/pricing/preview", new { lines = new[] { new { variant_id = VariantOf(scenario.Product), quantity = "1", modifiers = new[] { Guid.NewGuid() } } } }, Json);
        Assert.Equal("MODIFIERS_INVALID", await CodeOf(bad));
    }

    [Fact]
    public async Task Completing_consumes_the_stock_of_the_option_and_voiding_gives_it_back()
    {
        var scenario = await BurgerScenarioAsync(cheeseStock: "10");
        var client = scenario.Till.Client;
        var cheeseVariant = VariantOf(scenario.Cheese);
        var sale = await SaleWithModifiersAsync(scenario, "2", scenario.ExtraCheese, scenario.NoOnion);

        var done = await CompleteAsync(client, sale, CashPayment("40000.0000"));

        Assert.Equal(8m, await StockAsync(scenario.Till.BranchId, cheeseVariant));
        Assert.Equal(1, await CountAsync("inventory.stock_movements", $"type = 'MODIFIER_CONSUMPTION' AND source_id = '{IdOf(done)}' AND variant_id = '{cheeseVariant}' AND quantity = -2"));
        Assert.Equal(0, await CountAsync("inventory.stock_movements", $"type = 'SALE' AND source_id = '{IdOf(done)}'"));
        Assert.Equal(1000m, await ScalarAsync<decimal>("SELECT unit_cost_snapshot FROM sales.sale_lines WHERE sale_id = @id AND modifier_option_id = @o", ("id", IdOf(done)), ("o", scenario.ExtraCheese)));

        var voided = await OkAsync(await TryVoidAsync(scenario.Admin, done));
        Assert.Equal("VOIDED", voided["status"]!.GetValue<string>());
        Assert.Equal(10m, await StockAsync(scenario.Till.BranchId, cheeseVariant));
        Assert.Equal(1, await CountAsync("inventory.stock_movements", $"type = 'SALE_VOID' AND source_id = '{IdOf(done)}' AND variant_id = '{cheeseVariant}' AND quantity = 2"));
        // The void is idempotent in the ledger.
        await TryVoidAsync(scenario.Admin, done);
        Assert.Equal(10m, await StockAsync(scenario.Till.BranchId, cheeseVariant));
    }

    [Fact]
    public async Task Without_stock_of_the_consumed_variant_the_sale_is_rejected_naming_it()
    {
        var scenario = await BurgerScenarioAsync(cheeseStock: "1");
        var sale = await SaleWithModifiersAsync(scenario, "2", scenario.ExtraCheese);

        var response = await TryCompleteAsync(scenario.Till.Client, sale, [CashPayment("40000.0000")]);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var body = await ReadAsync(response);
        Assert.Equal("INSUFFICIENT_STOCK", body["code"]!.GetValue<string>());
        Assert.Contains(VariantOf(scenario.Cheese).ToString(), body.ToJsonString());
        Assert.Equal(1m, await StockAsync(scenario.Till.BranchId, VariantOf(scenario.Cheese)));
        Assert.Equal("DRAFT", await SaleStatusAsync(sale));
    }

    [Fact]
    public async Task The_document_discount_prorates_over_the_sub_lines_and_the_line_discount_does_not_apply_to_them()
    {
        var scenario = await BurgerScenarioAsync();
        var client = scenario.Till.Client;
        var sale = await SaleWithModifiersAsync(scenario, "1", scenario.ExtraCheese);

        var lineDiscounted = await OkAsync(await TryLineDiscountAsync(client, sale, IdOf(MainLine(sale)), "PERCENT", "5"));
        Assert.Null(SubLines(lineDiscounted).Single()["discount"]);
        Assert.Equal(17100m + 2000m, Dec(lineDiscounted["total"]));

        var plain = await SaleWithModifiersAsync(scenario, "1", scenario.ExtraCheese);
        var document = await OkAsync(await TryDocumentDiscountAsync(client, plain, "PERCENT", "5"));
        Assert.Equal(19000m, Dec(document["total"]));
        Assert.True(Dec(SubLines(document).Single()["document_discount_share"]) > 0m);
    }

    [Fact]
    public async Task A_no_discount_product_keeps_its_sub_lines_out_of_discounts()
    {
        var scenario = await BurgerScenarioAsync(noDiscount: true);
        var sale = await SaleWithModifiersAsync(scenario, "1", scenario.ExtraCheese);

        var response = await TryDocumentDiscountAsync(scenario.Till.Client, sale, "PERCENT", "5");

        Assert.Equal("PRODUCT_NOT_DISCOUNTABLE", await ProblemCodeAsync(response, HttpStatusCode.UnprocessableEntity));
    }

    [Fact]
    public async Task Splitting_moves_the_sub_lines_with_their_parent_and_they_cannot_be_assigned()
    {
        var scenario = await BurgerScenarioAsync();
        var client = scenario.Till.Client;
        var sale = await SaleWithModifiersAsync(scenario, "2", scenario.ExtraCheese);
        var parent = MainLine(sale);
        var sub = SubLines(sale).Single();
        await OkAsync(await SendVersionedAsync(client, HttpMethod.Post, $"/api/v1/sales/{IdOf(sale)}/customer", VersionOf(sale), new { customer_id = CustomerIds.ConsumidorFinal }));
        sale = await GetSaleAsync(client, sale);

        async Task<HttpResponseMessage> Split(params (Guid, string)[] lines)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/sales/{IdOf(sale)}/split") { Content = JsonContent.Create(new { parts = new[] { new { lines = lines.Select(line => new { line_id = line.Item1, quantity = line.Item2 }).ToArray() }, new { lines = new[] { new { line_id = IdOf(parent), quantity = "1" } } } } }, options: Json) };
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{VersionOf(sale)}\"");
            request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
            return await client.SendAsync(request);
        }

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Split((IdOf(sub), "1"))).StatusCode);
        var response = await Split((IdOf(parent), "1"));
        var body = await OkAsync(response, HttpStatusCode.Created);
        var child = body["data"]![0]!;
        var detail = await GetOkAsync(client, $"/api/v1/sales/{IdOf(child)}");
        Assert.Equal("1.000", SubLines(detail).Single()["quantity"]!.GetValue<string>());
        Assert.Equal(IdOf(MainLine(detail)), SubLines(detail).Single()["parent_line_id"]!.GetValue<Guid>());
        Assert.Equal(18000m + 2000m, Dec(detail["total"]));
    }

    [Fact]
    public async Task A_parked_sale_resumes_with_its_sub_lines()
    {
        var scenario = await BurgerScenarioAsync();
        var client = scenario.Till.Client;
        var sale = await SaleWithModifiersAsync(scenario, "1", scenario.ExtraCheese);

        var parked = await OkAsync(await SendVersionedAsync(client, HttpMethod.Post, $"/api/v1/sales/{IdOf(sale)}/park", VersionOf(sale), new { label = "Mesa 3" }));
        var resumed = await OkAsync(await SendVersionedAsync(client, HttpMethod.Post, $"/api/v1/sales/{IdOf(parked)}/resume", VersionOf(parked)));

        Assert.Single(SubLines(resumed));
        Assert.Equal(20000m, Dec(resumed["total"]));
    }

    [Fact]
    public async Task The_receipt_lists_the_modifiers_under_the_parent()
    {
        var scenario = await BurgerScenarioAsync();
        var sale = await SaleWithModifiersAsync(scenario, "1", scenario.ExtraCheese, scenario.NoOnion);
        var done = await CompleteAsync(scenario.Till.Client, sale, CashPayment("20000.0000"));

        var text = await (await GetAsync(scenario.Till.Client, $"/api/v1/sales/{IdOf(done)}/receipt?format=text")).Content.ReadAsStringAsync();

        var lines = text.Split('\n').Select(line => line.TrimEnd('\r')).ToList();
        var burger = lines.FindIndex(line => line.Contains("Hamburguesa", StringComparison.Ordinal));
        Assert.True(burger >= 0, text);
        Assert.Contains("1 unit x 18.000", lines[burger + 1]);
        Assert.StartsWith("  + Extra queso", lines[burger + 2], StringComparison.Ordinal);
        Assert.EndsWith("2.000", lines[burger + 2], StringComparison.Ordinal);
        Assert.Equal("  + Sin cebolla", lines[burger + 3]);
        Assert.All(lines.Where(line => !line.StartsWith("[QR]", StringComparison.Ordinal)), line => Assert.True(line.Length <= 48, line));
        var receipt = await GetOkAsync(scenario.Till.Client, $"/api/v1/sales/{IdOf(done)}/receipt");
        Assert.Equal(3, receipt["lines"]!.AsArray().Count);
        Assert.True(receipt["lines"]![1]!["is_modifier"]!.GetValue<bool>());
    }

    [Fact]
    public async Task The_facts_add_the_modifiers_to_the_parent_without_units_and_rebuild_agrees_including_the_void()
    {
        var scenario = await BurgerScenarioAsync();
        var today = await TodayAsync();
        var done = await CompleteAsync(scenario.Till.Client, await SaleWithModifiersAsync(scenario, "2", scenario.ExtraCheese), CashPayment("40000.0000"));
        var second = await CompleteAsync(scenario.Till.Client, await SaleWithModifiersAsync(scenario, "1", scenario.ExtraCheese), CashPayment("20000.0000"));
        await ProcessOutboxAsync();

        var range = $"from={today:yyyy-MM-dd}&to={today:yyyy-MM-dd}";
        var report = await ReportAsync(scenario.Admin, $"sales?{range}&group_by=variant&metrics=units,net,sales_count");
        var row = Row(report, "variant", VariantOf(scenario.Product).ToString());
        Assert.Equal(3m, decimal.Parse(row["units"]!.GetValue<string>(), System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(60000m, Dec(row["net"]));
        Assert.Equal(2, row["sales_count"]!.GetValue<int>());
        Assert.DoesNotContain(report["data"]!.AsArray(), node => node!["variant"]?.GetValue<string>() == VariantOf(scenario.Cheese).ToString());

        var clean = await WithScopeAsync(sp => sp.GetRequiredService<FactsRebuilder>().VerifyAsync(today.AddDays(-1), today, repair: false));
        Assert.Equal(0, clean.Value.Mismatches);

        await OkAsync(await TryVoidAsync(scenario.Admin, second));
        await ProcessOutboxAsync();
        var after = await ReportAsync(scenario.Admin, $"sales?{range}&group_by=variant&metrics=units,net");
        Assert.Equal(40000m, Dec(Row(after, "variant", VariantOf(scenario.Product).ToString())["net"]));
        var rebuilt = await WithScopeAsync(sp => sp.GetRequiredService<FactsRebuilder>().VerifyAsync(today.AddDays(-1), today, repair: false));
        Assert.Equal(0, rebuilt.Value.Mismatches);
        Assert.NotNull(done);
    }
}
