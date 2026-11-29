// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>POS-04 and CFG-05 through real sale lines, plus the preview endpoint.</summary>
[Collection(ApiCollection.Name)]
public sealed class SalesPricingTests(OpenPosFixture fixture) : SalesTestBase(fixture)
{
    private async Task<Guid> ProfileAsync(string name, decimal rate, bool? isDefault = null)
    {
        var admin = await CreateAdminClientAsync();
        var created = await CreateTaxRateAsync(admin, name, rate);
        return (await CreateTaxProfileAsync(admin, name, [created["id"]!.GetValue<Guid>()], isDefault))["id"]!.GetValue<Guid>();
    }

    // ----- CFG-05 through a real sale line ----------------------------------------------------------------------------------------

    [Fact]
    public async Task AddLine_ProductWithoutProfile_InheritsCategoryProfile()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var iva19 = await ProfileAsync("IVA 19%", 19);
        var bebidas = await CreateCategoryAsync(admin, "Bebidas", taxProfileId: iva19);
        var agua = await NewProductAsync("Agua", "11900.0000", categoryId: bebidas["id"]!.GetValue<Guid>());

        var sale = await AddAsync(till.Client, await NewSaleAsync(till.Client), agua);

        var line = sale["lines"]![0]!;
        Assert.Single(line["taxes"]!.AsArray());
        Assert.Equal("IVA 19%", line["taxes"]![0]!["name"]!.GetValue<string>());
        Assert.Equal(19m, Dec(line["taxes"]![0]!["rate"]));
        Assert.Equal(10000m, Dec(line["taxes"]![0]!["base"]));
        Assert.Equal(1900m, Dec(line["taxes"]![0]!["amount"]));
        Assert.Equal(10000m, Dec(line["net_amount"]));
        Assert.Equal(1900m, Dec(line["tax_amount"]));
        Assert.Equal(11900m, Total(sale));
        Assert.Equal(10000m, Total(sale, "subtotal"));
        Assert.Equal(1900m, Total(sale, "tax_total"));

        // The snapshot says where the profile came from, and the rows of sale_line_taxes exist.
        var snapshot = JsonNode.Parse((await ScalarAsync<string>("SELECT tax_profile_snapshot::text FROM sales.sale_lines WHERE sale_id = @id", ("id", IdOf(sale))))!)!;
        Assert.Equal("CATEGORY", snapshot["source"]!.GetValue<string>());
        Assert.Equal("IVA 19%", snapshot["profile_name"]!.GetValue<string>());
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM sales.sale_line_taxes")));
        Assert.Equal(1900m, (await ScalarAsync<decimal>("SELECT amount FROM sales.sale_line_taxes")));
        Assert.Equal("01", (await ScalarAsync<string>("SELECT fiscal_code FROM sales.sale_line_taxes")));
    }

    [Fact]
    public async Task AddLine_WithProductCategoryAndDefaultProfiles_FollowsResolutionOrder()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var iva19 = await ProfileAsync("IVA 19%", 19);
        var iva5 = await ProfileAsync("IVA 5%", 5);
        var bebidas = await CreateCategoryAsync(admin, "Bebidas", taxProfileId: iva19);
        var arroz = await NewProductAsync("Arroz", "10500.0000", categoryId: bebidas["id"]!.GetValue<Guid>(), taxProfileId: iva5);
        var sinCategoria = await NewProductAsync("Varios", "11900.0000");

        var sale = await NewSaleAsync(till.Client);
        sale = await AddAsync(till.Client, sale, arroz);
        sale = await AddAsync(till.Client, sale, sinCategoria);

        Assert.Equal("IVA 5%", sale["lines"]![0]!["taxes"]![0]!["name"]!.GetValue<string>());
        Assert.Equal(500m, Dec(sale["lines"]![0]!["tax_amount"]));
        Assert.Equal("IVA 19%", sale["lines"]![1]!["taxes"]![0]!["name"]!.GetValue<string>());
        Assert.Equal(1900m, Dec(sale["lines"]![1]!["tax_amount"]));
        Assert.Equal(new[] { "IVA 5%", "IVA 19%" }, sale["tax_breakdown"]!.AsArray().Select(node => node!["name"]!.GetValue<string>()));
        Assert.Equal(2400m, Total(sale, "tax_total"));
        Assert.Equal(22400m, Total(sale));
    }

    [Fact]
    public async Task CreateSale_AfterPricesIncludeTaxChange_KeepsModeOfOpenDrafts()
    {
        var till = await OpenTillAsync();
        await ProfileAsync("IVA 19%", 19);
        var product = await NewProductAsync("Gaseosa", "1000.0000");
        var before = await AddAsync(till.Client, await NewSaleAsync(till.Client), product, "3");
        Assert.Equal(3000m, Total(before));
        Assert.True(before["prices_include_tax"]!.GetValue<bool>());

        await SetBusinessAsync(new { prices_include_tax = false });
        var after = await AddAsync(till.Client, await NewSaleAsync(till.Client), product, "3");

        Assert.False(after["prices_include_tax"]!.GetValue<bool>());
        Assert.Equal(3000m, Total(after, "subtotal"));
        Assert.Equal(570m, Total(after, "tax_total"));
        Assert.Equal(3570m, Total(after));

        var again = await AddAsync(till.Client, before, product, "1");
        Assert.Equal(4000m, Total(again));
        Assert.True((await ScalarAsync<bool>("SELECT prices_include_tax_snapshot FROM sales.sales WHERE id = @id", ("id", IdOf(before)))));
    }

    [Fact]
    public async Task SetDocumentDiscount_WithTaxedLines_PersistsConsistentTotals()
    {
        var till = await OpenTillAsync("supervisor");
        var iva19 = await ProfileAsync("IVA 19%", 19);
        var a = await NewProductAsync("Aceite", "10000.0000", taxProfileId: iva19);
        var b = await NewProductAsync("Arroz", "2999.0000", sellBy: "WEIGHT", taxProfileId: iva19);
        var sale = await AddAsync(till.Client, await NewSaleAsync(till.Client), a, "3");
        sale = await AddAsync(till.Client, sale, b, "0.355");
        sale = await OkAsync(await TryDocumentDiscountAsync(till.Client, sale, "PERCENT", "7.5"));

        var lines = sale["lines"]!.AsArray();
        Assert.Equal(Total(sale), lines.Sum(node => Dec(node!["total"])));
        Assert.Equal(Total(sale, "subtotal"), lines.Sum(node => Dec(node!["net_amount"])));
        Assert.Equal(Total(sale, "tax_total"), lines.Sum(node => Dec(node!["tax_amount"])));
        Assert.Equal(Total(sale, "subtotal") + Total(sale, "tax_total"), Total(sale));
        Assert.Equal(Total(sale, "tax_total"), sale["tax_breakdown"]!.AsArray().Sum(node => Dec(node!["tax_amount"])));

        Assert.Equal(Total(sale), (await ScalarAsync<decimal>("SELECT total FROM sales.sales WHERE id = @id", ("id", IdOf(sale)))));
        Assert.Equal(Total(sale), (await ScalarAsync<decimal>("SELECT sum(total) FROM sales.sale_lines WHERE sale_id = @id", ("id", IdOf(sale)))));
        Assert.Equal(Total(sale, "tax_total"), (await ScalarAsync<decimal>("SELECT sum(amount) FROM sales.sale_line_taxes")));
        Assert.Equal(Dec(sale["document_discount"]!["amount"]), (await ScalarAsync<decimal>("SELECT doc_discount_amount FROM sales.sales WHERE id = @id", ("id", IdOf(sale)))));
    }

    // ----- preview --------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Preview_WithVariants_MatchesCartAndPersistsNothing()
    {
        var till = await OpenTillAsync();
        var iva19 = await ProfileAsync("IVA 19%", 19);
        var exento = (await CreateTaxProfileAsync(await CreateAdminClientAsync(), "Exento"))["id"]!.GetValue<Guid>();
        var a = await NewProductAsync("Aceite", "11900.0000", taxProfileId: iva19);
        var b = await NewProductAsync("Arroz", "2500.0000", taxProfileId: exento);

        var preview = await OkAsync(await till.Client.PostAsJsonAsync(
            "/api/v1/pricing/preview",
            new { lines = new object[] { new { variant_id = a.VariantId, quantity = "2" }, new { variant_id = b.VariantId, quantity = "1" } } },
            Json));

        Assert.Equal(1, preview["engine_version"]!.GetValue<int>());
        Assert.Equal("COP", preview["currency"]!.GetValue<string>());
        Assert.True(preview["prices_include_tax"]!.GetValue<bool>());
        Assert.Equal(26300m, Total(preview));
        Assert.Equal(22500m, Total(preview, "subtotal"));
        Assert.Equal(3800m, Total(preview, "tax_total"));
        Assert.Equal(2, preview["lines"]!.AsArray().Count);
        Assert.Equal(23800m, Dec(preview["lines"]![0]!["gross_amount"]));
        Assert.Equal("IVA 19%", preview["tax_breakdown"]![0]!["name"]!.GetValue<string>());
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM sales.sales")));

        var sale = await NewSaleAsync(till.Client);
        sale = await AddAsync(till.Client, sale, a, "2");
        sale = await AddAsync(till.Client, sale, b);
        Assert.Equal(Total(preview), Total(sale));
        Assert.Equal(Total(preview, "tax_total"), Total(sale, "tax_total"));
    }

    [Fact]
    public async Task Preview_WithExplicitPricesTaxesAndDiscounts_PricesThem()
    {
        var till = await OpenTillAsync();

        var excluded = await OkAsync(await till.Client.PostAsJsonAsync(
            "/api/v1/pricing/preview",
            new
            {
                prices_include_tax = false,
                document_discount = new { type = "AMOUNT", value = "1000" },
                lines = new object[]
                {
                    new { unit_price = "6000", quantity = "1", taxes = new[] { new { name = "IVA 19%", type = "PERCENT", rate = "19" } } },
                    new { unit_price = "4000", quantity = "1", no_discount = true },
                    new
                    {
                        unit_price = "1000",
                        quantity = "3",
                        discount = new { type = "PERCENT", value = "10" },
                        taxes = new object[] { new { name = "ICO 10%", type = "PERCENT", rate = "10" }, new { name = "Sobretasa", type = "PERCENT", rate = "5", is_compound = true }, new { name = "Bolsa", type = "FIXED_PER_UNIT", rate = "50" } },
                    },
                },
            },
            Json));

        // The 1000 is prorated over the two discountable lines (6000 and 2700 after its own 10 %): 690 and 310; the no_discount line takes none.
        // Line 1: 5310, IVA 1008.9 -> 1009. Line 3: 2390, ICO 239, 5 % of 2629 = 131.45 -> 131, fixed 3 x 50 = 150.
        Assert.Equal(690m, Dec(excluded["lines"]![0]!["document_discount_share"]));
        Assert.Equal(1009m, Dec(excluded["lines"]![0]!["tax_amount"]));
        Assert.Equal(0m, Dec(excluded["lines"]![1]!["document_discount_share"]));
        Assert.Equal(300m, Dec(excluded["lines"]![2]!["line_discount"]));
        Assert.Equal(310m, Dec(excluded["lines"]![2]!["document_discount_share"]));
        Assert.Equal(new[] { 239m, 131m, 150m }, excluded["lines"]![2]!["taxes"]!.AsArray().Select(node => Dec(node!["amount"])));
        Assert.Equal(1300m, Total(excluded, "discount_total"));
        Assert.Equal(5310m + 1009m + 4000m + 2390m + 239m + 131m + 150m, Total(excluded));
        Assert.Equal(1000m, Dec(excluded["document_discount_amount"]));

        var included = await OkAsync(await till.Client.PostAsJsonAsync(
            "/api/v1/pricing/preview",
            new { prices_include_tax = true, lines = new object[] { new { unit_price = "11900", taxes = new[] { new { name = "IVA 19%", type = "PERCENT", rate = "19" } } } } },
            Json));
        Assert.Equal(11900m, Total(included));
        Assert.Equal(10000m, Total(included, "subtotal"));
        Assert.Equal(1900m, Total(included, "tax_total"));
    }

    [Fact]
    public async Task Preview_WithCashRoundingIncrement_ReportsAdjustment()
    {
        var till = await OpenTillAsync();
        await SetBusinessAsync(new { cash_rounding_increment = "50" });

        var preview = await OkAsync(await till.Client.PostAsJsonAsync("/api/v1/pricing/preview", new { lines = new object[] { new { unit_price = "11930" } } }, Json));

        Assert.Equal(11930m, Total(preview));
        Assert.Equal(20m, Total(preview, "cash_rounding_adjustment"));
        Assert.Equal(11950m, Total(preview, "payable_in_cash"));
    }

    [Fact]
    public async Task Preview_WithInvalidInputOrMissingPermission_ReturnsErrors()
    {
        var till = await OpenTillAsync();
        async Task<(HttpStatusCode, string)> Preview(object body) => await FailureAsync(await till.Client.PostAsJsonAsync("/api/v1/pricing/preview", body, Json));

        Assert.Equal("VALIDATION_FAILED", (await Preview(new { lines = Array.Empty<object>() })).Item2);
        Assert.Equal("VALIDATION_FAILED", (await Preview(new { lines = new object[] { new { quantity = "1" } } })).Item2);
        Assert.Equal((HttpStatusCode.NotFound, "NOT_FOUND"), (await Preview(new { lines = new object[] { new { variant_id = Guid.NewGuid() } } })));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "INVALID_QUANTITY"), (await Preview(new { lines = new object[] { new { unit_price = "100", quantity = "0" } } })));
        Assert.Equal("VALIDATION_FAILED", (await Preview(new { lines = new object[] { new { unit_price = "100", discount = new { type = "PERCENT", value = "150" } } } })).Item2);
        Assert.Equal("VALIDATION_FAILED", (await Preview(new { lines = new object[] { new { unit_price = "-5" } } })).Item2);

        var noPermission = CreateAuthenticatedClient("sales.create");
        Assert.Equal(HttpStatusCode.Forbidden, (await noPermission.PostAsJsonAsync("/api/v1/pricing/preview", new { lines = new object[] { new { unit_price = "100" } } }, Json)).StatusCode);
    }

    [Fact]
    public async Task Preview_With501Lines_ReturnsLineLimitExceeded()
    {
        var till = await OpenTillAsync();
        var lines = Enumerable.Range(0, 501).Select(_ => new { unit_price = "100" }).ToArray();

        var response = await till.Client.PostAsJsonAsync("/api/v1/pricing/preview", new { lines }, Json);

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "LINE_LIMIT_EXCEEDED"), (await FailureAsync(response)));
    }
}
