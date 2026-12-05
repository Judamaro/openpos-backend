// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CLI-03 RN-1 to RN-4 and RN-7 to RN-8: loyalty points earned, redeemed and reversed, the program settings and the ledger.</summary>
[Collection(ApiCollection.Name)]
public sealed class CustomerLoyaltyTests(OpenPosFixture fixture) : MarketingTestBase(fixture)
{
    private async Task<Guid> StoreCreditMethodAsync(HttpClient admin) =>
        IdOf(await CreatedAsync(admin, "/api/v1/payment-methods", new { code = "fiado", name = "Fiado", kind = "STORE_CREDIT", requires_reference = false, sort_order = 9 }));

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

    // ----- earning ------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Complete_WithACustomerAndTheProgramOn_EarnsTheFloorOfTheTotalOverTheAmountPerPoint()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        await EnableLoyaltyAsync(admin);
        var customer = await NewCustomerAsync(admin);
        var sale = await SaleForAsync(till.Client, await PlainProductAsync("Mercado", "150500.0000"), customer);

        await CompleteAsync(till.Client, sale, CashPayment("150500.0000"));

        Assert.Equal(150, await PointsAsync(admin, customer));
        var entry = (await GetOkAsync(admin, $"/api/v1/customers/{customer}/loyalty"))["entries"]![0]!;
        Assert.Equal("EARN", entry["type"]!.GetValue<string>());
        Assert.Equal(150, entry["points"]!.GetValue<int>());
        Assert.Equal(IdOf(sale), entry["sale_id"]!.GetValue<Guid>());
        Assert.Equal(1, await OutboxCountAsync("loyalty.points_earned"));
    }

    [Fact]
    public async Task Complete_DoesNotEarnOnTheStoreCreditPartOfTheSale()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        await EnableLoyaltyAsync(admin);
        var method = await StoreCreditMethodAsync(admin);
        var customer = await CreatedAsync(admin, "/api/v1/customers", new { full_name = "Ana Credito", type = "PERSON" });
        await OkAsync(await SendVersionedAsync(admin, HttpMethod.Put, $"/api/v1/customers/{IdOf(customer)}/credit", customer["version"]!.GetValue<int>(), new { enabled = true, limit = "500000.0000" }));
        var sale = await SaleForAsync(till.Client, await PlainProductAsync("Mercado", "100000.0000"), IdOf(customer));

        await CompleteAsync(till.Client, sale, CashPayment("60000.0000", "60000.0000"), new { id = Guid.CreateVersion7(), method_id = method, amount = "40000.0000" });

        Assert.Equal(60, await PointsAsync(admin, IdOf(customer)));
    }

    [Fact]
    public async Task Complete_EarnsNothing_WithTheProgramOffWithoutACustomerOrBelowOnePoint()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var customer = await NewCustomerAsync(admin);
        var product = await PlainProductAsync("Mercado", "5000.0000");

        await CompleteAsync(till.Client, await SaleForAsync(till.Client, product, customer), CashPayment("5000.0000"));
        Assert.Equal(0, await CountAsync("customers.customer_loyalty_entries"));

        await EnableLoyaltyAsync(admin, "10000.0000");
        await CompleteAsync(till.Client, await SaleForAsync(till.Client, product, customer), CashPayment("5000.0000"));
        await CompleteAsync(till.Client, await SaleForAsync(till.Client, product, null), CashPayment("5000.0000"));

        Assert.Equal(0, await CountAsync("customers.customer_loyalty_entries"));
        Assert.Equal(0, await OutboxCountAsync("loyalty.points_earned"));
    }

    [Fact]
    public async Task Layaway_EarnsThePointsWhenTheLastPaymentCompletesTheSale()
    {
        var till = await OpenTillAsync();
        var (product, _, admin) = await TrackedProductAsync("Nevera", "300000.0000", "1");
        await EnableLoyaltyAsync(admin);
        var customer = await NewCustomerAsync(admin);
        var sale = await SaleForAsync(till.Client, product, customer);
        var started = await OkAsync(await PostVersionedAsync(till.Client, $"/api/v1/sales/{IdOf(sale)}/layaway", sale, new { payments = new[] { CashPayment("60000.0000") } }));

        Assert.Equal(0, await PointsAsync(admin, customer));

        var done = await OkAsync(await PostVersionedAsync(till.Client, $"/api/v1/sales/{IdOf(started)}/payments", started, new { payments = new[] { CashPayment("240000.0000") } }));

        Assert.Equal("COMPLETED", done["status"]!.GetValue<string>());
        Assert.Equal(300, await PointsAsync(admin, customer));
        Assert.Equal(1, await CountAsync("customers.customer_loyalty_entries", $"type = 'EARN' AND sale_id = '{IdOf(sale)}'"));
        var receipt = await GetOkAsync(till.Client, $"/api/v1/sales/{IdOf(done)}/receipt");
        Assert.Equal(300, receipt["loyalty"]!["earned"]!.GetValue<int>());
    }

    [Fact]
    public async Task Layaway_WithALoyaltyDiscount_ReturnsLayawayDiscountNotAllowed()
    {
        var till = await OpenTillAsync();
        var (product, _, admin) = await TrackedProductAsync("Nevera", "300000.0000", "1");
        await EnableLoyaltyAsync(admin);
        var customer = await NewCustomerAsync(admin);
        await GrantPointsAsync(admin, customer, 200);
        var redeemed = await RedeemAsync(till.Client, await SaleForAsync(till.Client, product, customer), 100);

        var response = await PostVersionedAsync(till.Client, $"/api/v1/sales/{IdOf(redeemed)}/layaway", redeemed, new { payments = new[] { CashPayment("60000.0000") } });

        Assert.Equal((HttpStatusCode.Conflict, "LAYAWAY_DISCOUNT_NOT_ALLOWED"), await FailureAsync(response));
        Assert.Equal(0, await CountAsync("sales.payments"));
    }

    // ----- redeeming ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Redeem_AppliesALoyaltyDocumentDiscountAndCompletingRedeemsThePointsAndEarnsOnTheNetTotal()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        await EnableLoyaltyAsync(admin);
        var customer = await NewCustomerAsync(admin);
        await GrantPointsAsync(admin, customer, 200);
        var sale = await SaleForAsync(till.Client, await PlainProductAsync("Mercado", "10000.0000"), customer);

        var redeemed = await RedeemAsync(till.Client, sale, 100);

        var discount = redeemed["document_discount"]!;
        Assert.Equal("LOYALTY", discount["source"]!.GetValue<string>());
        Assert.Equal(100, discount["loyalty_points"]!.GetValue<int>());
        Assert.Equal(1000m, Dec(discount["amount"]));
        Assert.Equal(9000m, Total(redeemed));
        Assert.Equal(200, await PointsAsync(admin, customer));

        await CompleteAsync(till.Client, redeemed, CashPayment("9000.0000"));

        // 200 - 100 redeemed + floor(9000 / 1000) earned: the redeemed amount is not taken out of the total twice.
        Assert.Equal(109, await PointsAsync(admin, customer));
        Assert.Equal(1, await CountAsync("customers.customer_loyalty_entries", "type = 'REDEEM' AND points = -100"));
        Assert.Equal(1, await OutboxCountAsync("loyalty.points_redeemed"));
        var receipt = await GetOkAsync(till.Client, $"/api/v1/sales/{IdOf(sale)}/receipt");
        Assert.Equal(9, receipt["loyalty"]!["earned"]!.GetValue<int>());
        Assert.Equal(109, receipt["loyalty"]!["balance"]!.GetValue<int>());
    }

    [Fact]
    public async Task Redeem_MoreThanTheBalanceOrBelowTheMinimum_ReturnsInsufficientPoints()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        await EnableLoyaltyAsync(admin, minimum: 50);
        var customer = await NewCustomerAsync(admin);
        await GrantPointsAsync(admin, customer, 80);
        var sale = await SaleForAsync(till.Client, await PlainProductAsync("Mercado", "10000.0000"), customer);

        var tooMany = await TryRedeemAsync(till.Client, sale, 81);
        Assert.Equal("INSUFFICIENT_POINTS", await ProblemCodeAsync(tooMany, HttpStatusCode.UnprocessableEntity));
        var tooFew = await TryRedeemAsync(till.Client, sale, 49);
        var problem = await ReadAsync(tooFew);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, tooFew.StatusCode);
        Assert.Equal("INSUFFICIENT_POINTS", problem["code"]!.GetValue<string>());
        Assert.Equal(50, problem["min_points_to_redeem"]!.GetValue<int>());
        Assert.Equal(80, problem["balance"]!.GetValue<int>());

        Assert.Equal(10000m, Total(await GetSaleAsync(till.Client, sale)));
        Assert.Equal(HttpStatusCode.OK, (await TryRedeemAsync(till.Client, sale, 50)).StatusCode);
    }

    [Fact]
    public async Task Redeem_WithTheProgramOffOrWithoutACustomer_IsRejected()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var customer = await NewCustomerAsync(admin);
        var product = await PlainProductAsync("Mercado", "10000.0000");

        var off = await TryRedeemAsync(till.Client, await SaleForAsync(till.Client, product, customer), 10);
        Assert.Equal("LOYALTY_DISABLED", await ProblemCodeAsync(off, HttpStatusCode.Conflict));

        await EnableLoyaltyAsync(admin);
        var anonymous = await TryRedeemAsync(till.Client, await SaleForAsync(till.Client, product, null), 10);
        Assert.Equal("CUSTOMER_REQUIRED", await ProblemCodeAsync(anonymous, HttpStatusCode.UnprocessableEntity));
    }

    [Fact]
    public async Task Redeem_RespectsNoDiscountLinesAndTheDiscountableAmount()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        await EnableLoyaltyAsync(admin);
        var customer = await NewCustomerAsync(admin);
        await GrantPointsAsync(admin, customer, 5000);
        var plain = await PlainProductAsync("Mercado", "10000.0000");
        var noDiscount = await NewProductAsync("Gaseosa", "3000.0000", noDiscount: true);

        var onlyNoDiscount = await SaleForAsync(till.Client, noDiscount, customer);
        Assert.Equal("PRODUCT_NOT_DISCOUNTABLE", await ProblemCodeAsync(await TryRedeemAsync(till.Client, onlyNoDiscount, 10), HttpStatusCode.UnprocessableEntity));

        var mixed = await AddAsync(till.Client, await SaleForAsync(till.Client, plain, customer), noDiscount);
        Assert.Equal("DISCOUNT_EXCEEDS_AMOUNT", await ProblemCodeAsync(await TryRedeemAsync(till.Client, mixed, 1001), HttpStatusCode.UnprocessableEntity));
        var ok = await RedeemAsync(till.Client, mixed, 1000);
        Assert.Equal(3000m, Total(ok));
    }

    [Fact]
    public async Task Redeem_WhenTheBalanceChangedBetweenApplyAndComplete_RejectsTheSaleUnderTheLock()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        await EnableLoyaltyAsync(admin);
        var customer = await NewCustomerAsync(admin);
        await GrantPointsAsync(admin, customer, 100);
        var sale = await RedeemAsync(till.Client, await SaleForAsync(till.Client, await PlainProductAsync("Mercado", "10000.0000"), customer), 100);
        await OkAsync(await PostAsync(admin, $"/api/v1/customers/{customer}/loyalty/adjustments", new { points = -60, reason = "Correccion" }), HttpStatusCode.Created);

        var response = await TryCompleteAsync(till.Client, sale, [CashPayment("9000.0000")]);

        Assert.Equal("INSUFFICIENT_POINTS", await ProblemCodeAsync(response, HttpStatusCode.UnprocessableEntity));
        Assert.Equal("DRAFT", await SaleStatusAsync(sale));
        Assert.Equal(0, await CountAsync("sales.payments"));
        Assert.Equal(0, await CountAsync("customers.customer_loyalty_entries", "type IN ('REDEEM', 'EARN')"));
        Assert.Equal(40, await PointsAsync(admin, customer));
    }

    [Fact]
    public async Task TwoSimultaneousSalesRedeemingTheSamePoints_AcceptOnlyOne()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        await EnableLoyaltyAsync(admin);
        var customer = await NewCustomerAsync(admin);
        await GrantPointsAsync(admin, customer, 100);
        var product = await PlainProductAsync("Mercado", "10000.0000");
        var first = await RedeemAsync(till.Client, await SaleForAsync(till.Client, product, customer), 100);
        var second = await RedeemAsync(till.Client, await SaleForAsync(till.Client, product, customer), 100);

        var responses = await Task.WhenAll(TryCompleteAsync(till.Client, first, [CashPayment("9000.0000")]), TryCompleteAsync(till.Client, second, [CashPayment("9000.0000")]));

        Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.OK));
        Assert.Equal("INSUFFICIENT_POINTS", await ProblemCodeAsync(responses.Single(response => response.StatusCode != HttpStatusCode.OK), HttpStatusCode.UnprocessableEntity));
        Assert.Equal(1, await CountAsync("customers.customer_loyalty_entries", "type = 'REDEEM'"));
        Assert.Equal(9, await PointsAsync(admin, customer));
    }

    [Fact]
    public async Task ChangingTheCustomerOfTheSale_DropsTheLoyaltyDiscount()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        await EnableLoyaltyAsync(admin);
        var customer = await NewCustomerAsync(admin);
        var other = await NewCustomerAsync(admin, "Beto Gomez");
        await GrantPointsAsync(admin, customer, 100);
        var sale = await RedeemAsync(till.Client, await SaleForAsync(till.Client, await PlainProductAsync("Mercado", "10000.0000"), customer), 100);

        var changed = await OkAsync(await SendVersionedAsync(till.Client, HttpMethod.Post, $"/api/v1/sales/{IdOf(sale)}/customer", VersionOf(sale), new { customer_id = other }));

        Assert.Null(changed["document_discount"]);
        Assert.Equal(10000m, Total(changed));
    }

    [Fact]
    public async Task RemovingTheLoyaltyDiscount_RestoresTheTotalAndAnUnappliedOneIsNotFound()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        await EnableLoyaltyAsync(admin);
        var customer = await NewCustomerAsync(admin);
        await GrantPointsAsync(admin, customer, 100);
        var sale = await RedeemAsync(till.Client, await SaleForAsync(till.Client, await PlainProductAsync("Mercado", "10000.0000"), customer), 50);

        var cleared = await OkAsync(await SendVersionedAsync(till.Client, HttpMethod.Delete, $"/api/v1/sales/{IdOf(sale)}/loyalty", VersionOf(sale)));

        Assert.Null(cleared["document_discount"]);
        Assert.Equal(10000m, Total(cleared));
        Assert.Equal(HttpStatusCode.NotFound, (await SendVersionedAsync(till.Client, HttpMethod.Delete, $"/api/v1/sales/{IdOf(sale)}/loyalty", VersionOf(cleared))).StatusCode);
    }

    // ----- one document discount per sale -------------------------------------------------------------------------------------------

    [Fact]
    public async Task DocumentDiscount_OfAnotherSourceReturnsDocumentDiscountTakenInEveryDirection()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        await EnableLoyaltyAsync(admin);
        await CreateCouponAsync(admin, "PROMO-10");
        var customer = await NewCustomerAsync(admin);
        await GrantPointsAsync(admin, customer, 500);
        var product = await PlainProductAsync("Mercado", "10000.0000");

        var manual = await OkAsync(await TryDocumentDiscountAsync(till.Client, await SaleForAsync(till.Client, product, customer), "PERCENT", "2"));
        Assert.Equal("DOCUMENT_DISCOUNT_TAKEN", await ProblemCodeAsync(await TryCouponAsync(till.Client, manual, "PROMO-10"), HttpStatusCode.Conflict));
        Assert.Equal("DOCUMENT_DISCOUNT_TAKEN", await ProblemCodeAsync(await TryRedeemAsync(till.Client, manual, 10), HttpStatusCode.Conflict));

        var withCoupon = await CouponAsync(till.Client, await SaleForAsync(till.Client, product, customer), "PROMO-10");
        Assert.Equal("DOCUMENT_DISCOUNT_TAKEN", await ProblemCodeAsync(await TryDocumentDiscountAsync(till.Client, withCoupon, "PERCENT", "2"), HttpStatusCode.Conflict));
        Assert.Equal("DOCUMENT_DISCOUNT_TAKEN", await ProblemCodeAsync(await TryRedeemAsync(till.Client, withCoupon, 10), HttpStatusCode.Conflict));

        var withPoints = await RedeemAsync(till.Client, await SaleForAsync(till.Client, product, customer), 10);
        Assert.Equal("DOCUMENT_DISCOUNT_TAKEN", await ProblemCodeAsync(await TryDocumentDiscountAsync(till.Client, withPoints, "PERCENT", "2"), HttpStatusCode.Conflict));
        var taken = await TryCouponAsync(till.Client, withPoints, "PROMO-10");
        var problem = await ReadAsync(taken);
        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
        Assert.Equal("LOYALTY", problem["source"]!.GetValue<string>());

        // Removing it frees the slot; the line discounts always combine.
        var freed = await OkAsync(await SendVersionedAsync(till.Client, HttpMethod.Delete, $"/api/v1/sales/{IdOf(withPoints)}/loyalty", VersionOf(withPoints)));
        var combined = await OkAsync(await TryLineDiscountAsync(till.Client, freed, LineId(freed, 0), "PERCENT", "3"));
        await OkAsync(await TryCouponAsync(till.Client, combined, "PROMO-10"));
    }

    [Fact]
    public async Task LoyaltyAndCoupon_AreNotBlockedByTheDiscountLimitOfTheCashierButAManualOneIs()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        await EnableLoyaltyAsync(admin);
        await CreateCouponAsync(admin, "MITAD-50", value: "50");
        var customer = await NewCustomerAsync(admin);
        await GrantPointsAsync(admin, customer, 600);
        var product = await PlainProductAsync("Mercado", "10000.0000");

        var manual = await TryDocumentDiscountAsync(till.Client, await SaleForAsync(till.Client, product, customer), "PERCENT", "50");
        Assert.Equal("DISCOUNT_LIMIT_EXCEEDED", await ProblemCodeAsync(manual, HttpStatusCode.Forbidden));

        var byCoupon = await CouponAsync(till.Client, await SaleForAsync(till.Client, product, customer), "MITAD-50");
        Assert.Equal(5000m, Total(byCoupon));
        var byPoints = await RedeemAsync(till.Client, await SaleForAsync(till.Client, product, customer), 500);
        Assert.Equal(5000m, Total(byPoints));

        // A line discount within the limit is not pushed over it by the share of the loyalty discount.
        var withLine = await OkAsync(await TryLineDiscountAsync(till.Client, byPoints, LineId(byPoints, 0), "PERCENT", "4"));
        Assert.Equal(4600m, Total(withLine));
    }

    // ----- void ---------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Void_ReversesTheEarnedPointsAndGivesBackTheRedeemedOnes()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        await EnableLoyaltyAsync(admin);
        var customer = await NewCustomerAsync(admin);
        await GrantPointsAsync(admin, customer, 200);
        var sale = await RedeemAsync(till.Client, await SaleForAsync(till.Client, await PlainProductAsync("Mercado", "10000.0000"), customer), 100);
        var done = await CompleteAsync(till.Client, sale, CashPayment("9000.0000"));
        Assert.Equal(109, await PointsAsync(admin, customer));

        await VoidAsync(till, done);

        Assert.Equal(200, await PointsAsync(admin, customer));
        var entries = (await GetOkAsync(admin, $"/api/v1/customers/{customer}/loyalty"))["entries"]!.AsArray();
        // The void writes both rows in one transaction (same millisecond), so their relative order is not pinned.
        var types = entries.Select(entry => entry!["type"]!.GetValue<string>()).ToArray();
        Assert.Equal(new[] { "EARN", "REDEEM", "ADJUSTMENT" }, types.Skip(2));
        Assert.Equal(new[] { "REFUND", "REVERSAL" }, types.Take(2).Order());
        Assert.Equal(new[] { -9, 100 }, entries.Take(2).Select(entry => entry!["points"]!.GetValue<int>()).Order());
    }

    [Fact]
    public async Task Void_CanLeaveTheBalanceNegativeAndItIsReportedNotBlocked()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        await EnableLoyaltyAsync(admin);
        var customer = await NewCustomerAsync(admin);
        var done = await CompleteAsync(till.Client, await SaleForAsync(till.Client, await PlainProductAsync("Mercado", "100000.0000"), customer), CashPayment("100000.0000"));
        await OkAsync(await PostAsync(admin, $"/api/v1/customers/{customer}/loyalty/adjustments", new { points = -100, reason = "Canje manual" }), HttpStatusCode.Created);

        await VoidAsync(till, done);

        Assert.Equal(-100, await PointsAsync(admin, customer));
    }

    [Fact]
    public async Task Void_WithTheBalanceAtTheFloor_WritesAReversalOfZeroPointsThatReconcilesAndCompletes()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        await EnableLoyaltyAsync(admin);
        var customer = await NewCustomerAsync(admin);
        var done = await CompleteAsync(till.Client, await SaleForAsync(till.Client, await PlainProductAsync("Mercado", "100000.0000"), customer), CashPayment("100000.0000"));
        var url = $"/api/v1/customers/{customer}/loyalty/adjustments";
        await OkAsync(await PostAsync(admin, url, new { points = -100, reason = "Canje manual" }), HttpStatusCode.Created);
        await OkAsync(await PostAsync(admin, url, new { points = -1_000_000_000, reason = "Piso" }), HttpStatusCode.Created);

        await VoidAsync(till, done);

        var latest = (await GetOkAsync(admin, $"/api/v1/customers/{customer}/loyalty"))["entries"]!.AsArray()[0]!;
        Assert.Equal("REVERSAL", latest["type"]!.GetValue<string>());
        Assert.Equal(0, latest["points"]!.GetValue<int>());
        Assert.Equal(-1_000_000_000, latest["balance_after"]!.GetValue<int>());
        Assert.Equal(-1_000_000_000, await PointsAsync(admin, customer));
    }

    // ----- ledger, adjustments, settings --------------------------------------------------------------------------------------------

    [Fact]
    public async Task Ledger_IsPaginatedNewestFirstAndAnAdjustmentIsAuditedWithAReason()
    {
        var admin = await CreateAdminClientAsync();
        var customer = await NewCustomerAsync(admin);
        await GrantPointsAsync(admin, customer, 10);
        await GrantPointsAsync(admin, customer, 5);
        await GrantPointsAsync(admin, customer, 1);

        var first = await GetOkAsync(admin, $"/api/v1/customers/{customer}/loyalty?limit=2");

        Assert.Equal(16, first["balance"]!.GetValue<int>());
        Assert.Equal(new[] { 1, 5 }, first["entries"]!.AsArray().Select(entry => entry!["points"]!.GetValue<int>()));
        Assert.Equal(new[] { 16, 15 }, first["entries"]!.AsArray().Select(entry => entry!["balance_after"]!.GetValue<int>()));
        var cursor = first["next_cursor"]!.GetValue<string>();
        var second = await GetOkAsync(admin, $"/api/v1/customers/{customer}/loyalty?limit=2&cursor={Uri.EscapeDataString(cursor)}");
        Assert.Equal(new[] { 10 }, second["entries"]!.AsArray().Select(entry => entry!["points"]!.GetValue<int>()));
        Assert.Null(second["next_cursor"]);
        Assert.Equal(3, await AuditCountAsync("customers.loyalty.adjusted"));
    }

    [Fact]
    public async Task Adjustment_NeedsAReasonANonZeroAmountAnIdentifiedCustomerAndThePermission()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var customer = await NewCustomerAsync(admin);

        Assert.Equal("VALIDATION_FAILED", (await FailureAsync(await PostAsync(admin, $"/api/v1/customers/{customer}/loyalty/adjustments", new { points = 5, reason = " " }))).Code);
        Assert.Equal("VALIDATION_FAILED", (await FailureAsync(await PostAsync(admin, $"/api/v1/customers/{customer}/loyalty/adjustments", new { points = 0, reason = "x" }))).Code);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "CUSTOMER_REQUIRED"), await FailureAsync(await PostAsync(admin, $"/api/v1/customers/{CustomerIds.ConsumidorFinal}/loyalty/adjustments", new { points = 5, reason = "x" })));
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(till.Client, $"/api/v1/customers/{customer}/loyalty/adjustments", new { points = 5, reason = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(admin, $"/api/v1/customers/{Guid.NewGuid()}/loyalty/adjustments", new { points = 5, reason = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(till.Client, $"/api/v1/customers/{customer}/loyalty")).StatusCode);
    }

    [Fact]
    public async Task Adjustment_WithTheSmallestIntegerOrOutsideTheBalanceRange_IsAValidationErrorNotAServerError()
    {
        var admin = await CreateAdminClientAsync();
        var customer = await NewCustomerAsync(admin);
        var url = $"/api/v1/customers/{customer}/loyalty/adjustments";

        Assert.Equal("VALIDATION_FAILED", (await FailureAsync(await PostAsync(admin, url, new { points = int.MinValue, reason = "x" }))).Code);
        await OkAsync(await PostAsync(admin, url, new { points = 1_000_000_000, reason = "Tope" }), HttpStatusCode.Created);
        Assert.Equal("VALIDATION_FAILED", (await FailureAsync(await PostAsync(admin, url, new { points = 1, reason = "Sobra" }))).Code);
        Assert.Equal(1_000_000_000, await PointsAsync(admin, customer));
        await OkAsync(await PostAsync(admin, url, new { points = -1_000_000_000, reason = "Baja" }), HttpStatusCode.Created);
        await OkAsync(await PostAsync(admin, url, new { points = -1_000_000_000, reason = "Piso" }), HttpStatusCode.Created);
        Assert.Equal("VALIDATION_FAILED", (await FailureAsync(await PostAsync(admin, url, new { points = -1, reason = "Debajo" }))).Code);
    }

    [Fact]
    public async Task Settings_StartOffAreValidatedAuditedAndNeedTheCouponsPermission()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var supervisor = await CreateSupervisorClientAsync();

        var defaults = await GetOkAsync(admin, "/api/v1/settings/loyalty");
        Assert.False(defaults["enabled"]!.GetValue<bool>());
        Assert.Equal(1000m, Dec(defaults["amount_per_point"]));
        Assert.Equal(10m, Dec(defaults["point_value"]));
        Assert.Equal(0, defaults["min_points_to_redeem"]!.GetValue<int>());

        var updated = await OkAsync(await SendAsync(supervisor.Client, HttpMethod.Patch, "/api/v1/settings/loyalty", new { enabled = true, point_value = "25.5000", min_points_to_redeem = 20 }));
        Assert.True(updated["enabled"]!.GetValue<bool>());
        Assert.Equal(25.5m, Dec(updated["point_value"]));
        Assert.Equal(1000m, Dec(updated["amount_per_point"]));
        Assert.Equal(1, await AuditCountAsync("loyalty.settings.updated"));

        Assert.Equal("VALIDATION_FAILED", (await FailureAsync(await SendAsync(admin, HttpMethod.Patch, "/api/v1/settings/loyalty", new { amount_per_point = "0.0000" }))).Code);
        Assert.Equal("VALIDATION_FAILED", (await FailureAsync(await SendAsync(admin, HttpMethod.Patch, "/api/v1/settings/loyalty", new { min_points_to_redeem = -1 }))).Code);
        Assert.Equal("VALIDATION_FAILED", (await FailureAsync(await SendAsync(admin, HttpMethod.Patch, "/api/v1/settings/loyalty", new { }))).Code);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(till.Client, "/api/v1/settings/loyalty")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(till.Client, HttpMethod.Patch, "/api/v1/settings/loyalty", new { enabled = false })).StatusCode);
    }

    [Fact]
    public async Task Receipt_ShowsThePointsEarnedAndTheBalanceOnTheTicket()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        await EnableLoyaltyAsync(admin);
        var customer = await NewCustomerAsync(admin);
        var done = await CompleteAsync(till.Client, await SaleForAsync(till.Client, await PlainProductAsync("Mercado", "42000.0000"), customer), CashPayment("42000.0000"));
        var plain = await CompleteAsync(till.Client, await SaleForAsync(till.Client, await PlainProductAsync("Otro", "1000.0000"), null), CashPayment("1000.0000"));

        var text = await (await GetAsync(till.Client, $"/api/v1/sales/{IdOf(done)}/receipt?format=text")).Content.ReadAsStringAsync();

        Assert.Contains("Puntos ganados", text);
        Assert.Contains("Saldo de puntos", text);
        Assert.Matches(@"Puntos ganados\s+42", text);
        Assert.Null((await GetOkAsync(till.Client, $"/api/v1/sales/{IdOf(plain)}/receipt"))["loyalty"]);
        Assert.DoesNotContain("Puntos ganados", await (await GetAsync(till.Client, $"/api/v1/sales/{IdOf(plain)}/receipt?format=text")).Content.ReadAsStringAsync());
    }
}
