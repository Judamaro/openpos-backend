// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>POS-03: line and document discounts, proration, role limits, reasons and overrides.</summary>
[Collection(ApiCollection.Name)]
public sealed class SalesDiscountTests(OpenPosFixture fixture) : SalesTestBase(fixture)
{
    private const string AboveLimit = "sales.discount.apply_above_limit";

    private async Task<JsonNode> SaleWithAsync(HttpClient client, params (Product Product, string Quantity)[] items)
    {
        var sale = await NewSaleAsync(client);
        foreach (var (product, quantity) in items)
        {
            sale = await AddAsync(client, sale, product, quantity);
        }

        return sale;
    }

    [Fact]
    public async Task SetLineDiscount_WithinCashierLimit_AppliesDiscount()
    {
        var till = await OpenTillAsync();
        var product = await NewProductAsync("Aceite", "10000.0000");
        var sale = await SaleWithAsync(till.Client, (product, "1"));

        var discounted = await OkAsync(await TryLineDiscountAsync(till.Client, sale, LineId(sale, 0), "PERCENT", "5", "CUSTOMER_LOYALTY"));

        var line = discounted["lines"]![0]!;
        Assert.Equal(9500m, Dec(line["net_amount"]));
        Assert.Equal(500m, Dec(line["discount"]!["amount"]));
        Assert.Equal("PERCENT", line["discount"]!["type"]!.GetValue<string>());
        Assert.Equal("CUSTOMER_LOYALTY", line["discount"]!["reason_code"]!.GetValue<string>());
        Assert.Null(line["discount"]!["authorized_by"]);
        Assert.Equal(9500m, Total(discounted));
        Assert.Equal(500m, Total(discounted, "discount_total"));
        Assert.Equal(0, (await OutboxCountAsync("sale.discount_applied")));
        Assert.Equal(0, (await AuditCountAsync("sale.discount.above_limit_applied")));
    }

    [Fact]
    public async Task SetLineDiscount_TenPercentOnTaxedLine_TaxesDiscountedBase()
    {
        var till = await OpenTillAsync("supervisor");
        var admin = await CreateAdminClientAsync();
        var rate = await CreateTaxRateAsync(admin, "IVA 19%", 19);
        await CreateTaxProfileAsync(admin, "IVA 19%", [rate["id"]!.GetValue<Guid>()]);
        var product = await NewProductAsync("Aceite", "10000.0000");
        var sale = await SaleWithAsync(till.Client, (product, "1"));
        Assert.Equal(1597m, Dec(sale["lines"]![0]!["tax_amount"]));

        var discounted = await OkAsync(await TryLineDiscountAsync(till.Client, sale, LineId(sale, 0), "PERCENT", "10"));

        var line = discounted["lines"]![0]!;
        Assert.Equal(9000m, Dec(line["total"]));
        Assert.Equal(1437m, Dec(line["tax_amount"]));
        Assert.Equal(7563m, Dec(line["net_amount"]));
        Assert.Equal(1437m, Dec(discounted["tax_breakdown"]![0]!["tax_amount"]));
        Assert.Equal(7563m, Total(discounted, "subtotal"));
        Assert.Equal(9000m, Total(discounted));
    }

    [Fact]
    public async Task SetDocumentDiscount_1000Over6000And4000_Prorates600And400()
    {
        var till = await OpenTillAsync("supervisor");
        var a = await NewProductAsync("Producto A", "6000.0000");
        var b = await NewProductAsync("Producto B", "4000.0000");
        var sale = await SaleWithAsync(till.Client, (a, "1"), (b, "1"));

        var discounted = await OkAsync(await TryDocumentDiscountAsync(till.Client, sale, "AMOUNT", "1000"));

        Assert.Equal(600m, Dec(discounted["lines"]![0]!["document_discount_share"]));
        Assert.Equal(400m, Dec(discounted["lines"]![1]!["document_discount_share"]));
        Assert.Equal(9000m, Total(discounted));
        Assert.Equal(1000m, Total(discounted, "discount_total"));
        Assert.Equal(1000m, Dec(discounted["document_discount"]!["amount"]));
        Assert.Equal("AMOUNT", discounted["document_discount"]!["type"]!.GetValue<string>());
        Assert.Equal("PROMOTION", discounted["document_discount"]!["reason_code"]!.GetValue<string>());
        Assert.Equal("AMOUNT", (await ScalarAsync<string>("SELECT doc_discount_type FROM sales.sales WHERE id = @id", ("id", IdOf(sale)))));
    }

    [Fact]
    public async Task SetDocumentDiscount_WithRoundingResidue_GivesItToFirstLargestLine()
    {
        var till = await OpenTillAsync();
        var products = new[] { await NewProductAsync("Uno", "1000.0000"), await NewProductAsync("Dos", "1000.0000"), await NewProductAsync("Tres", "1000.0000") };
        var sale = await SaleWithAsync(till.Client, (products[0], "1"), (products[1], "1"), (products[2], "1"));

        var discounted = await OkAsync(await TryDocumentDiscountAsync(till.Client, sale, "AMOUNT", "100"));

        Assert.Equal(new[] { 34m, 33m, 33m }, discounted["lines"]!.AsArray().Select(node => Dec(node!["document_discount_share"])));
        Assert.Equal(2900m, Total(discounted));
    }

    [Fact]
    public async Task SetLineDiscount_AboveCashierLimit_ReturnsDiscountLimitExceeded()
    {
        var till = await OpenTillAsync();
        var product = await NewProductAsync("Aceite", "10000.0000");
        var sale = await SaleWithAsync(till.Client, (product, "1"));

        var response = await TryLineDiscountAsync(till.Client, sale, LineId(sale, 0), "PERCENT", "6");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await ReadAsync(response);
        Assert.Equal("DISCOUNT_LIMIT_EXCEEDED", problem["code"]!.GetValue<string>());
        Assert.Equal("5.00", problem["limit"]!.GetValue<string>());
        Assert.Equal("6.00", problem["requested"]!.GetValue<string>());
        Assert.Contains("5", problem["detail"]!.GetValue<string>());
        Assert.Equal(10000m, Total(await GetSaleAsync(till.Client, sale)));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM sales.sale_lines WHERE discount_type IS NOT NULL")));
        var denied = await DeniedAuditAsync("DISCOUNT_LIMIT_EXCEEDED");
        Assert.Equal("sales.discount.apply_above_limit", denied!["permission"]!.GetValue<string>());
        Assert.StartsWith("PUT /api/v1/sales/{id}/lines/{lineId}/discount", denied["route"]!.GetValue<string>());
    }

    [Fact]
    public async Task SetLineDiscount_AboveLimitWithOverride_AppliesAuditsAndPublishes()
    {
        var till = await OpenTillAsync();
        var (_, supervisor) = await CreateSupervisorClientAsync();
        var product = await NewProductAsync("Aceite", "10000.0000");
        var sale = await SaleWithAsync(till.Client, (product, "1"));
        var token = await RequestOverrideAsync(till.Client, supervisor.Username, supervisor.Pin!, AboveLimit);

        var discounted = await OkAsync(await TryLineDiscountAsync(till.Client, sale, LineId(sale, 0), "PERCENT", "20", "MANAGER_COURTESY", token));

        Assert.Equal(8000m, Total(discounted));
        Assert.Equal(supervisor.Id, discounted["lines"]![0]!["discount"]!["authorized_by"]!.GetValue<Guid>());
        Assert.Equal(1, (await AuditCountAsync("sale.discount.above_limit_applied")));
        Assert.Equal(supervisor.Id, (await ScalarAsync<Guid>("SELECT authorized_by FROM platform.audit_log WHERE action = 'sale.discount.above_limit_applied'")));
        Assert.Equal(1, (await OutboxCountAsync("sale.discount_applied")));
        var payload = JsonNode.Parse((await ScalarAsync<string>("SELECT payload::text FROM platform.outbox WHERE type = 'sale.discount_applied'"))!)!;
        Assert.Equal(supervisor.Id, payload["authorized_by"]!.GetValue<Guid>());
        Assert.Equal("LINE", payload["scope"]!.GetValue<string>());
        Assert.True(payload["via_override_token"]!.GetValue<bool>());
        Assert.Equal("5.000000", payload["limit_percent"]!.GetValue<string>());

        // The token was consumed.
        var reused = await TryLineDiscountAsync(till.Client, discounted, LineId(discounted, 0), "PERCENT", "25", "MANAGER_COURTESY", token);
        Assert.Equal("OVERRIDE_INVALID", (await FailureAsync(reused)).Code);
    }

    [Fact]
    public async Task SetLineDiscount_WithOverrideOfOtherPermission_ReturnsOverrideInvalid()
    {
        var till = await OpenTillAsync();
        var (_, supervisor) = await CreateSupervisorClientAsync();
        var product = await NewProductAsync("Aceite", "10000.0000");
        var sale = await SaleWithAsync(till.Client, (product, "1"));
        var token = await RequestOverrideAsync(till.Client, supervisor.Username, supervisor.Pin!, "sales.price.override");

        var response = await TryLineDiscountAsync(till.Client, sale, LineId(sale, 0), "PERCENT", "20", "PROMOTION", token);

        Assert.Equal("OVERRIDE_INVALID", (await FailureAsync(response)).Code);
    }

    [Fact]
    public async Task SetDocumentDiscount_CombinedWithLineDiscountAboveLimit_ReturnsDiscountLimitExceeded()
    {
        var till = await OpenTillAsync();
        var product = await NewProductAsync("Aceite", "10000.0000");
        var sale = await SaleWithAsync(till.Client, (product, "1"));
        sale = await OkAsync(await TryLineDiscountAsync(till.Client, sale, LineId(sale, 0), "PERCENT", "4"));

        var response = await TryDocumentDiscountAsync(till.Client, sale, "PERCENT", "3");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = await ReadAsync(response);
        Assert.Equal("DISCOUNT_LIMIT_EXCEEDED", problem["code"]!.GetValue<string>());
        Assert.Equal("6.88", problem["requested"]!.GetValue<string>());
        Assert.Null((await GetSaleAsync(till.Client, sale))["document_discount"]);

        // 1 % more on top of the 4 % stays at 4.96 %.
        var within = await OkAsync(await TryDocumentDiscountAsync(till.Client, sale, "PERCENT", "1"));
        Assert.Equal(9504m, Total(within));
    }

    [Fact]
    public async Task SetDocumentDiscount_AboveLimitWithOverride_RecordsAuthorization()
    {
        var till = await OpenTillAsync();
        var (_, supervisor) = await CreateSupervisorClientAsync();
        var product = await NewProductAsync("Aceite", "10000.0000");
        var sale = await SaleWithAsync(till.Client, (product, "2"));
        Assert.Equal("DISCOUNT_LIMIT_EXCEEDED", (await FailureAsync(await TryDocumentDiscountAsync(till.Client, sale, "AMOUNT", "5000"))).Code);
        var token = await RequestOverrideAsync(till.Client, supervisor.Username, supervisor.Pin!, AboveLimit);

        var discounted = await OkAsync(await TryDocumentDiscountAsync(till.Client, sale, "AMOUNT", "5000", "OTHER", token));

        Assert.Equal(15000m, Total(discounted));
        Assert.Equal(supervisor.Id, discounted["document_discount"]!["authorized_by"]!.GetValue<Guid>());
        Assert.Equal(supervisor.Id, (await ScalarAsync<Guid>("SELECT doc_discount_authorized_by FROM sales.sales WHERE id = @id", ("id", IdOf(sale)))));
        Assert.Equal("DOCUMENT", JsonNode.Parse((await ScalarAsync<string>("SELECT payload::text FROM platform.outbox WHERE type = 'sale.discount_applied'"))!)!["scope"]!.GetValue<string>());
    }

    [Fact]
    public async Task SetLineDiscount_BySupervisorAboveLimit_UsesOwnPermission()
    {
        var till = await OpenTillAsync("supervisor");
        var product = await NewProductAsync("Aceite", "10000.0000");
        var sale = await SaleWithAsync(till.Client, (product, "1"));

        var discounted = await OkAsync(await TryLineDiscountAsync(till.Client, sale, LineId(sale, 0), "PERCENT", "40"));
        Assert.Equal(6000m, Total(discounted));
        Assert.Equal(1, (await OutboxCountAsync("sale.discount_applied")));
        Assert.False(JsonNode.Parse((await ScalarAsync<string>("SELECT payload::text FROM platform.outbox WHERE type = 'sale.discount_applied'"))!)!["via_override_token"]!.GetValue<bool>());

        var full = await OkAsync(await TryLineDiscountAsync(till.Client, discounted, LineId(discounted, 0), "PERCENT", "100"));
        Assert.Equal(0m, Total(full));
        Assert.Equal(0m, Dec(full["lines"]![0]!["net_amount"]));
    }

    [Fact]
    public async Task SetLineDiscount_WithMissingOrUnknownReason_FollowsRequireDiscountReasonSetting()
    {
        var till = await OpenTillAsync();
        var product = await NewProductAsync("Aceite", "10000.0000");
        var sale = await SaleWithAsync(till.Client, (product, "1"));

        var missing = await TryLineDiscountAsync(till.Client, sale, LineId(sale, 0), "PERCENT", "5", reason: null);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "DISCOUNT_REASON_REQUIRED"), (await FailureAsync(missing)));
        var unknown = await TryLineDiscountAsync(till.Client, sale, LineId(sale, 0), "PERCENT", "5", reason: "NOPE");
        Assert.Equal("VALIDATION_FAILED", (await FailureAsync(unknown)).Code);
        var lowercase = await OkAsync(await TryLineDiscountAsync(till.Client, sale, LineId(sale, 0), "PERCENT", "1", reason: "damaged_item"));
        Assert.Equal("DAMAGED_ITEM", lowercase["lines"]![0]!["discount"]!["reason_code"]!.GetValue<string>());

        await SetBusinessAsync(new { require_discount_reason = false });
        var optional = await OkAsync(await TryDocumentDiscountAsync(till.Client, lowercase, "AMOUNT", "100", reason: null));
        Assert.Null(optional["document_discount"]!["reason_code"]);
    }

    [Fact]
    public async Task SetLineDiscount_WithExcessiveAmountOrBadPercentage_ReturnsErrors()
    {
        var till = await OpenTillAsync("supervisor");
        var product = await NewProductAsync("Aceite", "10000.0000");
        var sale = await SaleWithAsync(till.Client, (product, "1"));
        var line = LineId(sale, 0);

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "DISCOUNT_EXCEEDS_AMOUNT"), (await FailureAsync(await TryLineDiscountAsync(till.Client, sale, line, "AMOUNT", "10001"))));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "DISCOUNT_EXCEEDS_AMOUNT"), (await FailureAsync(await TryDocumentDiscountAsync(till.Client, sale, "AMOUNT", "10001"))));
        Assert.Equal("VALIDATION_FAILED", (await FailureAsync(await TryLineDiscountAsync(till.Client, sale, line, "PERCENT", "100.01"))).Code);
        Assert.Equal("VALIDATION_FAILED", (await FailureAsync(await TryLineDiscountAsync(till.Client, sale, line, "PERCENT", "0"))).Code);
        Assert.Equal("VALIDATION_FAILED", (await FailureAsync(await TryLineDiscountAsync(till.Client, sale, line, "PERCENT", "5.555"))).Code);
        Assert.Equal((HttpStatusCode.NotFound, "NOT_FOUND"), (await FailureAsync(await TryLineDiscountAsync(till.Client, sale, Guid.NewGuid(), "PERCENT", "5"))));

        var exact = await OkAsync(await TryLineDiscountAsync(till.Client, sale, line, "AMOUNT", "10000"));
        Assert.Equal(0m, Total(exact));
    }

    [Fact]
    public async Task SetDocumentDiscount_WithNoDiscountProduct_ExcludesItFromProration()
    {
        var till = await OpenTillAsync("supervisor");
        var cigarettes = await NewProductAsync("Cigarrillos", "4000.0000", noDiscount: true);
        var a = await NewProductAsync("Producto A", "6000.0000");
        var sale = await SaleWithAsync(till.Client, (a, "1"), (cigarettes, "1"));

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "PRODUCT_NOT_DISCOUNTABLE"), (await FailureAsync(await TryLineDiscountAsync(till.Client, sale, LineId(sale, 1), "PERCENT", "5"))));

        var discounted = await OkAsync(await TryDocumentDiscountAsync(till.Client, sale, "AMOUNT", "1000"));
        Assert.Equal(1000m, Dec(discounted["lines"]![0]!["document_discount_share"]));
        Assert.Equal(0m, Dec(discounted["lines"]![1]!["document_discount_share"]));
        Assert.True(discounted["lines"]![1]!["no_discount"]!.GetValue<bool>());
        Assert.Equal(9000m, Total(discounted));

        // A document of only no_discount lines cannot take a document discount.
        var onlyCigarettes = await SaleWithAsync(till.Client, (cigarettes, "1"));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "PRODUCT_NOT_DISCOUNTABLE"), (await FailureAsync(await TryDocumentDiscountAsync(till.Client, onlyCigarettes, "PERCENT", "10"))));
    }

    [Fact]
    public async Task ClearDiscounts_AfterCartChanges_RestoresTotals()
    {
        var till = await OpenTillAsync("supervisor");
        var a = await NewProductAsync("Producto A", "6000.0000");
        var b = await NewProductAsync("Producto B", "4000.0000");
        var sale = await SaleWithAsync(till.Client, (a, "1"), (b, "1"));
        sale = await OkAsync(await TryDocumentDiscountAsync(till.Client, sale, "PERCENT", "10"));
        Assert.Equal(9000m, Total(sale));

        // Doubling a line re-prorates the percentage discount.
        sale = await OkAsync(await TryPatchLineAsync(till.Client, sale, LineId(sale, 0), new { quantity = "2" }));
        Assert.Equal(1200m, Dec(sale["lines"]![0]!["document_discount_share"]));
        Assert.Equal(400m, Dec(sale["lines"]![1]!["document_discount_share"]));
        Assert.Equal(14400m, Total(sale));

        // A line discount stops merging and is removed with DELETE.
        sale = await OkAsync(await TryLineDiscountAsync(till.Client, sale, LineId(sale, 1), "PERCENT", "10"));
        Assert.Equal(400m, Dec(sale["lines"]![1]!["discount"]!["amount"]));
        sale = await AddAsync(till.Client, sale, b);
        Assert.Equal(3, sale["lines"]!.AsArray().Count);

        sale = await OkAsync(await SendVersionedAsync(till.Client, HttpMethod.Delete, $"/api/v1/sales/{IdOf(sale)}/lines/{LineId(sale, 1)}/discount", VersionOf(sale)));
        Assert.Null(sale["lines"]![1]!["discount"]);
        sale = await OkAsync(await SendVersionedAsync(till.Client, HttpMethod.Delete, $"/api/v1/sales/{IdOf(sale)}/discount", VersionOf(sale)));
        Assert.Null(sale["document_discount"]);
        Assert.Equal(0m, Total(sale, "discount_total"));
        Assert.Equal(12000m + 4000m + 4000m, Total(sale));
    }

    [Fact]
    public async Task RemoveLine_WithDocumentAmountAboveRemainder_ClampsDiscount()
    {
        var till = await OpenTillAsync("supervisor");
        var a = await NewProductAsync("Producto A", "6000.0000");
        var b = await NewProductAsync("Producto B", "4000.0000");
        var sale = await SaleWithAsync(till.Client, (a, "1"), (b, "1"));
        sale = await OkAsync(await TryDocumentDiscountAsync(till.Client, sale, "AMOUNT", "7000"));

        sale = await OkAsync(await SendVersionedAsync(till.Client, HttpMethod.Delete, $"/api/v1/sales/{IdOf(sale)}/lines/{LineId(sale, 0)}", VersionOf(sale)));

        Assert.Equal(4000m, Dec(sale["lines"]![0]!["document_discount_share"]));
        Assert.Equal(0m, Total(sale));

        // Emptying the cart drops the document discount.
        sale = await OkAsync(await SendVersionedAsync(till.Client, HttpMethod.Delete, $"/api/v1/sales/{IdOf(sale)}/lines/{LineId(sale, 0)}", VersionOf(sale)));
        Assert.Null(sale["document_discount"]);
    }

    [Fact]
    public async Task ListDiscountReasons_AfterMigration_ReturnsSeededReasons()
    {
        var till = await OpenTillAsync();

        var body = await OkAsync(await GetAsync(till.Client, "/api/v1/discount-reasons"));

        Assert.Equal(new[] { "CUSTOMER_LOYALTY", "DAMAGED_ITEM", "PROMOTION", "MANAGER_COURTESY", "OTHER" }, body["data"]!.AsArray().Select(node => node!["code"]!.GetValue<string>()));
    }

    [Fact]
    public async Task SetLineDiscount_WithoutDiscountPermission_ReturnsForbidden()
    {
        var till = await OpenTillAsync();
        var product = await NewProductAsync("Aceite", "10000.0000");
        var sale = await SaleWithAsync(till.Client, (product, "1"));
        var noDiscountRole = CreateAuthenticatedClient("sales.create");

        var response = await TryLineDiscountAsync(noDiscountRole, sale, LineId(sale, 0), "PERCENT", "5");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
