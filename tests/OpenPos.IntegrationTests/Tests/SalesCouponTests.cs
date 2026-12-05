// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CLI-03 RN-5 to RN-8: coupons, their use by sales (consumed at completion under the lock of the coupon) and their release on void.</summary>
[Collection(ApiCollection.Name)]
public sealed class SalesCouponTests(OpenPosFixture fixture) : MarketingTestBase(fixture)
{
    private async Task<JsonNode> VoidAsync(Till till, JsonNode sale)
    {
        var supervisor = await CreateSupervisorClientAsync();
        var token = await RequestOverrideAsync(till.Client, supervisor.User.Username, supervisor.User.Pin!, "sales.void");
        return await OkAsync(await TryVoidAsync(till.Client, sale, overrideToken: token));
    }

    private static Task<HttpResponseMessage> PostVersionedAsync(HttpClient client, string url, JsonNode sale, object body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body, options: Json) };
        request.Headers.TryAddWithoutValidation("If-Match", $"\"{VersionOf(sale)}\"");
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return client.SendAsync(request);
    }

    // ----- CRUD ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Create_StoresTheCodeInUpperCaseWithTheDefaultsAndPublishesAuditsAndLists()
    {
        var supervisor = await CreateSupervisorClientAsync();

        var coupon = await CreateCouponAsync(supervisor.Client, "  verano-25 ", "AMOUNT", "5000", new { min_purchase = "20000", max_uses = 10, max_uses_per_customer = 2 });

        Assert.Equal("VERANO-25", coupon["code"]!.GetValue<string>());
        Assert.Equal("AMOUNT", coupon["type"]!.GetValue<string>());
        Assert.Equal(5000m, Dec(coupon["value"]));
        Assert.Equal(20000m, Dec(coupon["min_purchase"]));
        Assert.Equal("ACTIVE", coupon["status"]!.GetValue<string>());
        Assert.Equal(0, coupon["uses"]!.GetValue<int>());
        Assert.Equal(10, coupon["max_uses"]!.GetValue<int>());
        Assert.Null(coupon["valid_to"]);
        Assert.NotNull(coupon["valid_from"]);
        Assert.Equal(1, await AuditCountAsync("coupon.created"));
        Assert.Equal(1, await OutboxCountAsync("coupon.created"));
        var list = await GetOkAsync(supervisor.Client, "/api/v1/coupons");
        Assert.Equal("VERANO-25", list["data"]![0]!["code"]!.GetValue<string>());
        Assert.Equal("VERANO-25", (await GetOkAsync(supervisor.Client, $"/api/v1/coupons/{IdOf(coupon)}"))["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task Create_RejectsAnInvalidCodeValueAndALowerCaseDuplicate()
    {
        var admin = await CreateAdminClientAsync();
        await CreateCouponAsync(admin, "PROMO-10");

        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await FailureAsync(await PostAsync(admin, "/api/v1/coupons", new { code = "promo-10", type = "PERCENT", value = "5" })));
        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await FailureAsync(await PostAsync(admin, "/api/v1/coupons", new { code = "AB", type = "PERCENT", value = "5" })));
        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await FailureAsync(await PostAsync(admin, "/api/v1/coupons", new { code = "MAL_CODIGO", type = "PERCENT", value = "5" })));
        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await FailureAsync(await PostAsync(admin, "/api/v1/coupons", new { code = "OTRO-1", type = "PERCENT", value = "100.5" })));
        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await FailureAsync(await PostAsync(admin, "/api/v1/coupons", new { code = "OTRO-1", type = "AMOUNT", value = "0" })));
        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await FailureAsync(await PostAsync(admin, "/api/v1/coupons", new { code = "OTRO-1", value = "5" })));
        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await FailureAsync(await PostAsync(admin, "/api/v1/coupons", new { code = "OTRO-1", type = "PERCENT", value = "5", valid_from = Iso(Clock.UtcNow), valid_to = Iso(Clock.UtcNow.AddDays(-1)) })));
        Assert.Equal(1, await CountAsync("sales.coupons"));
    }

    [Fact]
    public async Task Update_NeedsIfMatchChangesFieldsClearsLimitsArchivesAndPublishes()
    {
        var admin = await CreateAdminClientAsync();
        var coupon = await CreateCouponAsync(admin, "PROMO-10", extra: new { max_uses = 5, min_purchase = "1000" });

        var stale = await SendVersionedAsync(admin, HttpMethod.Patch, $"/api/v1/coupons/{IdOf(coupon)}", 99, new { value = 15 });
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);

        var changed = await OkAsync(await SendVersionedAsync(admin, HttpMethod.Patch, $"/api/v1/coupons/{IdOf(coupon)}", VersionOf(coupon), new { value = 15, max_uses = (int?)null, status = "ARCHIVED" }));

        Assert.Equal(15m, Dec(changed["value"]));
        Assert.Null(changed["max_uses"]);
        Assert.Equal(1000m, Dec(changed["min_purchase"]));
        Assert.Equal("ARCHIVED", changed["status"]!.GetValue<string>());
        Assert.Equal(VersionOf(coupon) + 1, VersionOf(changed));
        Assert.Equal(1, await AuditCountAsync("coupon.updated"));
        Assert.Equal(1, await OutboxCountAsync("coupon.updated"));
        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await FailureAsync(await SendVersionedAsync(admin, HttpMethod.Patch, $"/api/v1/coupons/{IdOf(coupon)}", VersionOf(changed), new { value = 101 })));
        var archivedOnly = await OkAsync(await GetAsync(admin, "/api/v1/coupons?status=ARCHIVED"));
        Assert.Single(archivedOnly["data"]!.AsArray());
        Assert.Empty((await GetOkAsync(admin, "/api/v1/coupons?status=ACTIVE"))["data"]!.AsArray());
    }

    [Fact]
    public async Task Update_ToTheCodeOfAnotherCoupon_IsRejected()
    {
        var admin = await CreateAdminClientAsync();
        await CreateCouponAsync(admin, "UNO-111");
        var other = await CreateCouponAsync(admin, "DOS-222");

        var response = await SendVersionedAsync(admin, HttpMethod.Patch, $"/api/v1/coupons/{IdOf(other)}", VersionOf(other), new { code = "uno-111" });

        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await FailureAsync(response));
    }

    [Fact]
    public async Task Delete_RemovesAnUnusedCouponButNotOneThatASaleUsed()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var unused = await CreateCouponAsync(admin, "SINUSO-1");
        var used = await CreateCouponAsync(admin, "USADO-1");
        var sale = await CouponAsync(till.Client, await SaleForAsync(till.Client, await PlainProductAsync("Mercado", "10000.0000"), null), "USADO-1");
        await CompleteAsync(till.Client, sale, CashPayment("9000.0000"));

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(admin, HttpMethod.Delete, $"/api/v1/coupons/{IdOf(unused)}")).StatusCode);
        Assert.Equal((HttpStatusCode.Conflict, "INVALID_STATE"), await FailureAsync(await SendAsync(admin, HttpMethod.Delete, $"/api/v1/coupons/{IdOf(used)}")));
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(admin, $"/api/v1/coupons/{IdOf(unused)}")).StatusCode);
        Assert.Equal(1, await CountAsync("sales.coupons"));
    }

    [Fact]
    public async Task Coupons_NeedTheCouponsPermission()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var coupon = await CreateCouponAsync(admin, "PROMO-10");

        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(till.Client, "/api/v1/coupons")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(till.Client, $"/api/v1/coupons/{IdOf(coupon)}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(till.Client, "/api/v1/coupons", new { code = "NUEVO-1", type = "PERCENT", value = "5" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendVersionedAsync(till.Client, HttpMethod.Patch, $"/api/v1/coupons/{IdOf(coupon)}", VersionOf(coupon), new { value = 20 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(till.Client, HttpMethod.Delete, $"/api/v1/coupons/{IdOf(coupon)}")).StatusCode);
        var supervisor = await CreateSupervisorClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(supervisor.Client, "/api/v1/coupons")).StatusCode);
    }

    // ----- applying and consuming ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Apply_APercentCoupon_SetsTheCouponDiscountAndCompletingConsumesTheUse()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var coupon = await CreateCouponAsync(admin, "PROMO-10", extra: new { max_uses = 5 });
        var sale = await SaleForAsync(till.Client, await PlainProductAsync("Mercado", "20000.0000"), null);

        var applied = await CouponAsync(till.Client, sale, "promo-10");

        var discount = applied["document_discount"]!;
        Assert.Equal("COUPON", discount["source"]!.GetValue<string>());
        Assert.Equal("PROMO-10", discount["coupon_code"]!.GetValue<string>());
        Assert.Equal(IdOf(coupon), discount["coupon_id"]!.GetValue<Guid>());
        Assert.Equal(2000m, Dec(discount["amount"]));
        Assert.Equal(18000m, Total(applied));
        Assert.Equal(0, await RedemptionsAsync("true"));

        var done = await CompleteAsync(till.Client, applied, CashPayment("18000.0000"));

        Assert.Equal("COMPLETED", done["status"]!.GetValue<string>());
        Assert.Equal(1, await RedemptionsAsync());
        Assert.Equal(2000m, await ScalarAsync<decimal>("SELECT amount FROM sales.coupon_redemptions"));
        Assert.Equal(1, await OutboxCountAsync("coupon.redeemed"));
        Assert.Equal(1, (await GetOkAsync(admin, $"/api/v1/coupons/{IdOf(coupon)}"))["uses"]!.GetValue<int>());
    }

    [Fact]
    public async Task Apply_AnAmountCouponIsCappedToWhatCanBeDiscountedAndSkipsNoDiscountLines()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        await CreateCouponAsync(admin, "GRAN-50", "AMOUNT", "50000");
        var plain = await PlainProductAsync("Mercado", "10000.0000");
        var noDiscount = await NewProductAsync("Gaseosa", "3000.0000", noDiscount: true);
        var sale = await AddAsync(till.Client, await SaleForAsync(till.Client, plain, null), noDiscount);

        var applied = await CouponAsync(till.Client, sale, "GRAN-50");

        Assert.Equal(10000m, Dec(applied["document_discount"]!["amount"]));
        Assert.Equal(3000m, Total(applied));
        var onlyNoDiscount = await SaleForAsync(till.Client, noDiscount, null);
        Assert.Equal("PRODUCT_NOT_DISCOUNTABLE", await ProblemCodeAsync(await TryCouponAsync(till.Client, onlyNoDiscount, "GRAN-50"), HttpStatusCode.UnprocessableEntity));
    }

    [Fact]
    public async Task Apply_AnInvalidCoupon_ReturnsCouponInvalidWithTheReasonOfEachRule()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var past = Clock.UtcNow.AddDays(-10);
        var customer = await NewCustomerAsync(admin);
        var archived = await CreateCouponAsync(admin, "ARCHIVADO");
        await OkAsync(await SendVersionedAsync(admin, HttpMethod.Patch, $"/api/v1/coupons/{IdOf(archived)}", VersionOf(archived), new { status = "ARCHIVED" }));
        await CreateCouponAsync(admin, "FUTURO-1", extra: new { valid_from = Iso(Clock.UtcNow.AddDays(1)) });
        await CreateCouponAsync(admin, "VENCIDO-1", extra: new { valid_from = Iso(past), valid_to = Iso(Clock.UtcNow.AddDays(-1)) });
        await CreateCouponAsync(admin, "MINIMO-1", extra: new { min_purchase = "10000.01" });
        await CreateCouponAsync(admin, "AGOTADO-1", extra: new { max_uses = 1 });
        await CreateCouponAsync(admin, "CLIENTE-1", extra: new { max_uses_per_customer = 1 });
        var product = await PlainProductAsync("Mercado", "10000.0000");

        Assert.Equal("NOT_FOUND", await ReasonOfAsync(await TryCouponAsync(till.Client, await SaleForAsync(till.Client, product, null), "NOEXISTE")));
        Assert.Equal("INACTIVE", await ReasonOfAsync(await TryCouponAsync(till.Client, await SaleForAsync(till.Client, product, null), "ARCHIVADO")));
        Assert.Equal("NOT_STARTED", await ReasonOfAsync(await TryCouponAsync(till.Client, await SaleForAsync(till.Client, product, null), "FUTURO-1")));
        Assert.Equal("EXPIRED", await ReasonOfAsync(await TryCouponAsync(till.Client, await SaleForAsync(till.Client, product, null), "VENCIDO-1")));
        Assert.Equal("MIN_PURCHASE", await ReasonOfAsync(await TryCouponAsync(till.Client, await SaleForAsync(till.Client, product, null), "MINIMO-1")));
        Assert.Equal("CUSTOMER_REQUIRED", await ReasonOfAsync(await TryCouponAsync(till.Client, await SaleForAsync(till.Client, product, null), "CLIENTE-1")));

        var first = await CouponAsync(till.Client, await SaleForAsync(till.Client, product, null), "AGOTADO-1");
        await CompleteAsync(till.Client, first, CashPayment("9000.0000"));
        Assert.Equal("EXHAUSTED", await ReasonOfAsync(await TryCouponAsync(till.Client, await SaleForAsync(till.Client, product, null), "AGOTADO-1")));

        var byCustomer = await CouponAsync(till.Client, await SaleForAsync(till.Client, product, customer), "CLIENTE-1");
        await CompleteAsync(till.Client, byCustomer, CashPayment("9000.0000"));
        Assert.Equal("CUSTOMER_EXHAUSTED", await ReasonOfAsync(await TryCouponAsync(till.Client, await SaleForAsync(till.Client, product, customer), "CLIENTE-1")));
        var another = await NewCustomerAsync(admin, "Beto Gomez");
        Assert.Equal(HttpStatusCode.OK, (await TryCouponAsync(till.Client, await SaleForAsync(till.Client, product, another), "CLIENTE-1")).StatusCode);
    }

    [Fact]
    public async Task Apply_TheMinimumPurchaseIsComparedWithTheLinesBeforeTheDocumentDiscount()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        await CreateCouponAsync(admin, "MINIMO-1", extra: new { min_purchase = "10000" });
        var product = await PlainProductAsync("Mercado", "10000.0000");

        var applied = await TryCouponAsync(till.Client, await SaleForAsync(till.Client, product, null), "MINIMO-1");

        Assert.Equal(HttpStatusCode.OK, applied.StatusCode);
    }

    [Fact]
    public async Task Complete_WhenTheCouponWasArchivedOrExpiredAfterApplyingIt_ReturnsCouponInvalidAndLeavesTheSaleDraft()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var archived = await CreateCouponAsync(admin, "ARCHIVO-1");
        var expiring = await CreateCouponAsync(admin, "VENCE-1", extra: new { valid_from = Iso(Clock.UtcNow.AddDays(-10)), valid_to = Iso(Clock.UtcNow.AddDays(1)) });
        var product = await PlainProductAsync("Mercado", "10000.0000");
        var first = await CouponAsync(till.Client, await SaleForAsync(till.Client, product, null), "ARCHIVO-1");
        var second = await CouponAsync(till.Client, await SaleForAsync(till.Client, product, null), "VENCE-1");
        await OkAsync(await SendVersionedAsync(admin, HttpMethod.Patch, $"/api/v1/coupons/{IdOf(archived)}", VersionOf(archived), new { status = "ARCHIVED" }));
        await OkAsync(await SendVersionedAsync(admin, HttpMethod.Patch, $"/api/v1/coupons/{IdOf(expiring)}", VersionOf(expiring), new { valid_to = Iso(Clock.UtcNow.AddDays(-1)) }));

        Assert.Equal("INACTIVE", await ReasonOfAsync(await TryCompleteAsync(till.Client, first, [CashPayment("9000.0000")])));
        Assert.Equal("EXPIRED", await ReasonOfAsync(await TryCompleteAsync(till.Client, second, [CashPayment("9000.0000")])));

        Assert.Equal("DRAFT", await SaleStatusAsync(first));
        Assert.Equal("DRAFT", await SaleStatusAsync(second));
        Assert.Equal(0, await RedemptionsAsync("true"));
        Assert.Equal(0, await CountAsync("sales.payments"));
    }

    [Fact]
    public async Task TwoSimultaneousCompletesForTheLastUse_AcceptOneAndTheOtherFailsWithExhausted()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        await CreateCouponAsync(admin, "ULTIMO-1", extra: new { max_uses = 1 });
        var product = await PlainProductAsync("Mercado", "10000.0000");
        var first = await CouponAsync(till.Client, await SaleForAsync(till.Client, product, null), "ULTIMO-1");
        var second = await CouponAsync(till.Client, await SaleForAsync(till.Client, product, null), "ULTIMO-1");

        var responses = await Task.WhenAll(TryCompleteAsync(till.Client, first, [CashPayment("9000.0000")]), TryCompleteAsync(till.Client, second, [CashPayment("9000.0000")]));

        Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.OK));
        Assert.Equal("EXHAUSTED", await ReasonOfAsync(responses.Single(response => response.StatusCode != HttpStatusCode.OK)));
        Assert.Equal(1, await RedemptionsAsync());
        Assert.Equal(1, await CountAsync("sales.sales", "status = 'COMPLETED'"));
        Assert.Equal(1, await CountAsync("sales.sales", "status = 'DRAFT'"));
    }

    [Fact]
    public async Task TwoSimultaneousCompletesOfTheSameCustomerWithAPerCustomerLimit_AcceptOnlyOne()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        await CreateCouponAsync(admin, "UNICO-1", extra: new { max_uses_per_customer = 1 });
        var customer = await NewCustomerAsync(admin);
        var product = await PlainProductAsync("Mercado", "10000.0000");
        var first = await CouponAsync(till.Client, await SaleForAsync(till.Client, product, customer), "UNICO-1");
        var second = await CouponAsync(till.Client, await SaleForAsync(till.Client, product, customer), "UNICO-1");

        var responses = await Task.WhenAll(TryCompleteAsync(till.Client, first, [CashPayment("9000.0000")]), TryCompleteAsync(till.Client, second, [CashPayment("9000.0000")]));

        Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.OK));
        Assert.Equal("CUSTOMER_EXHAUSTED", await ReasonOfAsync(responses.Single(response => response.StatusCode != HttpStatusCode.OK)));
        Assert.Equal(1, await RedemptionsAsync());
    }

    [Fact]
    public async Task Void_ReleasesTheUseSoTheCouponCanBeUsedAgain()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var coupon = await CreateCouponAsync(admin, "ULTIMO-1", extra: new { max_uses = 1 });
        var product = await PlainProductAsync("Mercado", "10000.0000");
        var done = await CompleteAsync(till.Client, await CouponAsync(till.Client, await SaleForAsync(till.Client, product, null), "ULTIMO-1"), CashPayment("9000.0000"));
        Assert.Equal("EXHAUSTED", await ReasonOfAsync(await TryCouponAsync(till.Client, await SaleForAsync(till.Client, product, null), "ULTIMO-1")));

        await VoidAsync(till, done);

        Assert.Equal(0, await RedemptionsAsync());
        Assert.Equal(1, await RedemptionsAsync("released_at IS NOT NULL"));
        Assert.Equal(0, (await GetOkAsync(admin, $"/api/v1/coupons/{IdOf(coupon)}"))["uses"]!.GetValue<int>());
        var again = await CouponAsync(till.Client, await SaleForAsync(till.Client, product, null), "ULTIMO-1");
        Assert.Equal("COMPLETED", (await CompleteAsync(till.Client, again, CashPayment("9000.0000")))["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task Layaway_WithACouponDiscount_ReturnsLayawayDiscountNotAllowedAndWritesNothing()
    {
        var till = await OpenTillAsync();
        var (product, branchId, admin) = await TrackedProductAsync("Nevera", "300000.0000", "1");
        await CreateCouponAsync(admin, "SEPARA-10", extra: new { max_uses = 1 });
        var customer = await NewCustomerAsync(admin);
        var sale = await CouponAsync(till.Client, await SaleForAsync(till.Client, product, customer), "SEPARA-10");

        var response = await PostVersionedAsync(till.Client, $"/api/v1/sales/{IdOf(sale)}/layaway", sale, new { payments = new[] { CashPayment("60000.0000") } });

        Assert.Equal((HttpStatusCode.Conflict, "LAYAWAY_DISCOUNT_NOT_ALLOWED"), await FailureAsync(response));
        Assert.Equal(0, await CountAsync("sales.payments"));
        Assert.Equal(0m, await ScalarAsync<decimal>("SELECT coalesce((SELECT reserved FROM inventory.stock_levels WHERE branch_id = @b AND variant_id = @v), 0)", ("b", branchId), ("v", product.VariantId)));
        var cleared = await OkAsync(await SendVersionedAsync(till.Client, HttpMethod.Delete, $"/api/v1/sales/{IdOf(sale)}/coupon", VersionOf(sale)));
        var started = await OkAsync(await PostVersionedAsync(till.Client, $"/api/v1/sales/{IdOf(cleared)}/layaway", cleared, new { payments = new[] { CashPayment("60000.0000") } }));
        Assert.Equal("PARTIALLY_PAID", started["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task RemovingTheCoupon_FreesTheDiscountAndAnUnappliedOneIsNotFound()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        await CreateCouponAsync(admin, "PROMO-10");
        var sale = await CouponAsync(till.Client, await SaleForAsync(till.Client, await PlainProductAsync("Mercado", "10000.0000"), null), "PROMO-10");

        var cleared = await OkAsync(await SendVersionedAsync(till.Client, HttpMethod.Delete, $"/api/v1/sales/{IdOf(sale)}/coupon", VersionOf(sale)));

        Assert.Null(cleared["document_discount"]);
        Assert.Equal(10000m, Total(cleared));
        Assert.Equal(HttpStatusCode.NotFound, (await SendVersionedAsync(till.Client, HttpMethod.Delete, $"/api/v1/sales/{IdOf(sale)}/coupon", VersionOf(cleared))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await TryDocumentDiscountAsync(till.Client, cleared, "PERCENT", "2")).StatusCode);
    }

    [Fact]
    public async Task ApplyingACoupon_NeedsACodeAnIfMatchAndADraft()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        await CreateCouponAsync(admin, "PROMO-10");
        var sale = await SaleForAsync(till.Client, await PlainProductAsync("Mercado", "10000.0000"), null);

        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await FailureAsync(await TryCouponAsync(till.Client, sale, " ")));
        Assert.Equal(HttpStatusCode.PreconditionRequired, (await SendVersionedAsync(till.Client, HttpMethod.Put, $"/api/v1/sales/{IdOf(sale)}/coupon", 0, new { code = "PROMO-10" }, withIfMatch: false)).StatusCode);
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await SendVersionedAsync(till.Client, HttpMethod.Put, $"/api/v1/sales/{IdOf(sale)}/coupon", 99, new { code = "PROMO-10" })).StatusCode);
        var done = await CompleteAsync(till.Client, sale, CashPayment("10000.0000"));
        Assert.Equal((HttpStatusCode.Conflict, "SALE_NOT_EDITABLE"), await FailureAsync(await TryCouponAsync(till.Client, done, "PROMO-10")));
        Assert.Equal((HttpStatusCode.Conflict, "SALE_NOT_EDITABLE"), await FailureAsync(await TryRedeemAsync(till.Client, done, 5)));
    }
}
