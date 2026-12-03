// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>POS-05: splitting a DRAFT sale into child sales that are charged separately.</summary>
[Collection(ApiCollection.Name)]
public sealed class SalesSplitTests(OpenPosFixture fixture) : CheckoutTestBase(fixture)
{
    private static object Part(params (Guid LineId, string Quantity)[] lines) =>
        new { lines = lines.Select(line => new { line_id = line.LineId, quantity = line.Quantity }).ToArray() };

    private static Task<HttpResponseMessage> TrySplitAsync(HttpClient client, JsonNode sale, object[] parts, string? idempotencyKey = null, int? version = null, bool withIfMatch = true)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/sales/{IdOf(sale)}/split") { Content = JsonContent.Create(new { parts }, options: Json) };
        if (withIfMatch)
        {
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{version ?? VersionOf(sale)}\"");
        }

        request.Headers.Add("Idempotency-Key", idempotencyKey ?? Guid.NewGuid().ToString());
        return client.SendAsync(request);
    }

    private async Task<JsonNode[]> SplitAsync(HttpClient client, JsonNode sale, params object[] parts)
    {
        var body = await OkAsync(await TrySplitAsync(client, sale, parts), HttpStatusCode.Created);
        return [.. body["data"]!.AsArray().Select(child => child!)];
    }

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
    public async Task Split_TwoAccounts_CreatesTwoDraftSalesAndMarksTheOriginalSplit()
    {
        var till = await OpenTillAsync();
        var beer = await PlainProductAsync("Cerveza", "5000.0000");
        var burger = await PlainProductAsync("Hamburguesa", "18000.0000");
        var sale = await SaleWithAsync(till.Client, (beer, "3"), (burger, "1"));
        await OkAsync(await SendVersionedAsync(till.Client, HttpMethod.Post, $"/api/v1/sales/{IdOf(sale)}/customer", VersionOf(sale), new { customer_id = CustomerIds.ConsumidorFinal }));
        sale = await GetSaleAsync(till.Client, sale);
        var beerLine = LineId(sale, 0);
        var burgerLine = LineId(sale, 1);

        var response = await TrySplitAsync(till.Client, sale, [Part((beerLine, "2")), Part((beerLine, "1"), (burgerLine, "1"))]);
        var body = await OkAsync(response, HttpStatusCode.Created);
        var children = body["data"]!.AsArray();

        Assert.Equal(2, children.Count);
        Assert.Equal("SPLIT", await SaleStatusAsync(sale));
        var parent = await GetSaleAsync(till.Client, sale);
        Assert.Equal("SPLIT", parent["status"]!.GetValue<string>());
        Assert.Equal(children.Select(child => child!["id"]!.GetValue<Guid>()), parent["split_into"]!.AsArray().Select(id => id!.GetValue<Guid>()));
        Assert.Equal(33000m, Total(parent));

        var first = children[0]!;
        var second = children[1]!;
        Assert.All(children, child =>
        {
            Assert.Equal("DRAFT", child!["status"]!.GetValue<string>());
            Assert.Equal(IdOf(sale), child["split_from_id"]!.GetValue<Guid>());
            Assert.Equal(till.RegisterId, child["register_id"]!.GetValue<Guid>());
            Assert.Equal(till.TerminalId, child["terminal_id"]!.GetValue<Guid>());
            Assert.Equal(till.SessionId, child["cash_session_id"]!.GetValue<Guid>());
            Assert.Equal(till.User.Id, child["cashier_id"]!.GetValue<Guid>());
            Assert.Equal(CustomerIds.ConsumidorFinal, child["customer"]!["id"]!.GetValue<Guid>());
            Assert.Empty(child["split_into"]!.AsArray());
        });
        Assert.Equal(10000m, Total(first));
        Assert.Equal("2.000", first["lines"]![0]!["quantity"]!.GetValue<string>());
        Assert.Equal(23000m, Total(second));
        Assert.Equal(2, second["lines"]!.AsArray().Count);
        Assert.Equal("Hamburguesa", second["lines"]![1]!["name"]!.GetValue<string>().Split(' ')[0]);
        Assert.Equal("DRAFT", await SaleStatusAsync(first));
        Assert.Equal(1, await OutboxCountAsync("sale.split"));
        var payload = JsonNode.Parse((await ScalarAsync<string>("SELECT payload::text FROM platform.outbox WHERE type = 'sale.split'"))!)!;
        Assert.Equal(IdOf(sale), payload["sale_id"]!.GetValue<Guid>());
        Assert.Equal(2, payload["child_sale_ids"]!.AsArray().Count);
        Assert.Equal(response.Headers.Location!.ToString(), $"/api/v1/sales/{IdOf(sale)}");
    }

    [Fact]
    public async Task Split_ParentAfterwards_CannotBeEditedCompletedOrSplitAgain()
    {
        var till = await OpenTillAsync();
        var product = await PlainProductAsync("Cerveza", "5000.0000");
        var sale = await SaleWithAsync(till.Client, (product, "2"));
        await SplitAsync(till.Client, sale, Part((LineId(sale, 0), "1")), Part((LineId(sale, 0), "1")));
        var parent = await GetSaleAsync(till.Client, sale);

        var add = await TryAddLineAsync(till.Client, parent, new { variant_id = product.VariantId, quantity = "1" });
        var complete = await TryCompleteAsync(till.Client, parent, [CashPayment("10000.0000")]);
        var again = await TrySplitAsync(till.Client, parent, [Part((LineId(sale, 0), "1")), Part((LineId(sale, 0), "1"))]);
        var park = await SendVersionedAsync(till.Client, HttpMethod.Post, $"/api/v1/sales/{IdOf(sale)}/park", VersionOf(parent), new { });

        Assert.Equal("SALE_NOT_EDITABLE", await ProblemCodeAsync(add, HttpStatusCode.Conflict));
        Assert.Equal("SALE_NOT_EDITABLE", await ProblemCodeAsync(complete, HttpStatusCode.Conflict));
        Assert.Equal("SALE_NOT_EDITABLE", await ProblemCodeAsync(again, HttpStatusCode.Conflict));
        Assert.Equal("SALE_NOT_EDITABLE", await ProblemCodeAsync(park, HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Split_ParkedSale_ReturnsSaleNotEditable()
    {
        var till = await OpenTillAsync();
        var sale = await SaleWithAsync(till.Client, (await PlainProductAsync("Cerveza", "5000.0000"), "2"));
        var lineId = LineId(sale, 0);
        var parked = await OkAsync(await SendVersionedAsync(till.Client, HttpMethod.Post, $"/api/v1/sales/{IdOf(sale)}/park", VersionOf(sale), new { }));

        var response = await TrySplitAsync(till.Client, parked, [Part((lineId, "1")), Part((lineId, "1"))]);

        Assert.Equal("SALE_NOT_EDITABLE", await ProblemCodeAsync(response, HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Split_WithPriceOverrideAndDiscounts_CarriesThemToTheChildren()
    {
        var till = await OpenTillAsync("supervisor");
        var beer = await PlainProductAsync("Cerveza", "5000.0000");
        var burger = await PlainProductAsync("Hamburguesa", "18000.0000");
        var sale = await NewSaleAsync(till.Client);
        sale = await OkAsync(await TryAddLineAsync(till.Client, sale, new { variant_id = beer.VariantId, quantity = "3", unit_price = "4000" }));
        sale = await AddAsync(till.Client, sale, burger, "1");
        sale = await OkAsync(await TryLineDiscountAsync(till.Client, sale, LineId(sale, 0), "AMOUNT", "1000", "PROMOTION"));
        sale = await OkAsync(await TryLineDiscountAsync(till.Client, sale, LineId(sale, 1), "PERCENT", "10", "PROMOTION"));
        sale = await OkAsync(await TryDocumentDiscountAsync(till.Client, sale, "AMOUNT", "2000", "PROMOTION"));
        Assert.True(Dec(sale["lines"]![0]!["unit_price"]) == 4000m && sale["lines"]![0]!["unit_price_overridden"]!.GetValue<bool>());
        var beerLine = LineId(sale, 0);
        var burgerLine = LineId(sale, 1);
        var original = Total(sale);

        var children = await SplitAsync(till.Client, sale, Part((beerLine, "1")), Part((beerLine, "2")), Part((burgerLine, "1")));

        // Line AMOUNT 1000 over 1 and 2 beers: 333 and 667 (the residue goes to the largest portion).
        Assert.Equal(333m, Dec(children[0]["lines"]![0]!["discount"]!["amount"]));
        Assert.Equal(667m, Dec(children[1]["lines"]![0]!["discount"]!["amount"]));
        Assert.All(children.Take(2), child =>
        {
            var line = child["lines"]![0]!;
            Assert.Equal(4000m, Dec(line["unit_price"]));
            Assert.True(line["unit_price_overridden"]!.GetValue<bool>());
            Assert.Equal("AMOUNT", line["discount"]!["type"]!.GetValue<string>());
            Assert.Equal("PROMOTION", line["discount"]!["reason_code"]!.GetValue<string>());
        });
        var burgerDiscount = children[2]["lines"]![0]!["discount"]!;
        Assert.Equal("PERCENT", burgerDiscount["type"]!.GetValue<string>());
        Assert.Equal(10m, Dec(burgerDiscount["value"]));

        // Document AMOUNT 2000 prorated by the net of each child, the amounts add up exactly.
        Assert.All(children, child => Assert.Equal("AMOUNT", child["document_discount"]!["type"]!.GetValue<string>()));
        Assert.Equal(2000m, children.Sum(child => Dec(child["document_discount"]!["amount"])));
        Assert.All(children, child => Assert.Equal("PROMOTION", child["document_discount"]!["reason_code"]!.GetValue<string>()));
        Assert.Equal(original, children.Sum(child => Total(child)));
        Assert.Equal(Total(sale, "discount_total"), children.Sum(child => Total(child, "discount_total")));
        Assert.Equal(1, await OutboxCountAsync("sale.split"));
        Assert.Equal(0, await OutboxCountAsync("sale.discount_applied"));
    }

    [Fact]
    public async Task Split_DiscountAuthorizedByASupervisorOverride_IsCopiedWithoutAskingAgain()
    {
        var cashier = await OpenTillAsync();
        var (_, supervisor) = await CreateSupervisorClientAsync();
        var product = await PlainProductAsync("Aceite", "10000.0000");
        var sale = await SaleWithAsync(cashier.Client, (product, "2"));
        var token = await RequestOverrideAsync(cashier.Client, supervisor.Username, supervisor.Pin!, "sales.discount.apply_above_limit");
        sale = await OkAsync(await TryDocumentDiscountAsync(cashier.Client, sale, "PERCENT", "50", "PROMOTION", token));
        Assert.Equal(supervisor.Id, sale["document_discount"]!["authorized_by"]!.GetValue<Guid>());

        var children = await SplitAsync(cashier.Client, sale, Part((LineId(sale, 0), "1")), Part((LineId(sale, 0), "1")));

        Assert.All(children, child =>
        {
            Assert.Equal(supervisor.Id, child["document_discount"]!["authorized_by"]!.GetValue<Guid>());
            Assert.Equal("PERCENT", child["document_discount"]!["type"]!.GetValue<string>());
            Assert.Equal(50m, Dec(child["document_discount"]!["value"]));
            Assert.Equal(5000m, Total(child));
        });
    }

    [Fact]
    public async Task Split_WithTaxedProducts_RecalculatesTotalsWithTheEngine()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var rate = await CreateTaxRateAsync(admin, "IVA 19%", 19);
        var profile = await CreateTaxProfileAsync(admin, "IVA 19%", [rate["id"]!.GetValue<Guid>()]);
        var product = await PlainProductAsync("Aceite", "10000.0000", profile["id"]!.GetValue<Guid>());
        var sale = await SaleWithAsync(till.Client, (product, "3"));

        var children = await SplitAsync(till.Client, sale, Part((LineId(sale, 0), "1")), Part((LineId(sale, 0), "2")));

        Assert.Equal(10000m, Total(children[0]));
        Assert.Equal(20000m, Total(children[1]));
        Assert.Equal(1597m, Total(children[0], "tax_total"));
        Assert.Equal(3193m, Total(children[1], "tax_total"));
        Assert.Equal(Total(sale), children.Sum(child => Total(child)));
        Assert.Equal(Total(sale, "tax_total"), children.Sum(child => Total(child, "tax_total")));
    }

    [Fact]
    public async Task Split_WithUnassignedOrOverAssignedQuantity_ReturnsSplitIncompleteWithPerLineDetail()
    {
        var till = await OpenTillAsync();
        var beer = await PlainProductAsync("Cerveza", "5000.0000");
        var burger = await PlainProductAsync("Hamburguesa", "18000.0000");
        var sale = await SaleWithAsync(till.Client, (beer, "3"), (burger, "1"));
        var beerLine = LineId(sale, 0);
        var burgerLine = LineId(sale, 1);

        var response = await TrySplitAsync(till.Client, sale, [Part((beerLine, "1"), (burgerLine, "2")), Part((beerLine, "1"))]);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var problem = await ReadAsync(response);
        Assert.Equal("SPLIT_INCOMPLETE", problem["code"]!.GetValue<string>());
        var lines = problem["lines"]!.AsArray();
        Assert.Equal(2, lines.Count);
        Assert.Equal(beerLine, lines[0]!["line_id"]!.GetValue<Guid>());
        Assert.Equal("3.000", lines[0]!["quantity"]!.GetValue<string>());
        Assert.Equal("2.000", lines[0]!["assigned"]!.GetValue<string>());
        Assert.Equal(burgerLine, lines[1]!["line_id"]!.GetValue<Guid>());
        Assert.Equal("1.000", lines[1]!["quantity"]!.GetValue<string>());
        Assert.Equal("2.000", lines[1]!["assigned"]!.GetValue<string>());
        Assert.Equal("DRAFT", await SaleStatusAsync(sale));
        Assert.Equal(1, await CountAsync("sales.sales"));
    }

    [Fact]
    public async Task Split_WithFractionalUnitQuantity_ReturnsInvalidQuantity()
    {
        var till = await OpenTillAsync();
        var sale = await SaleWithAsync(till.Client, (await PlainProductAsync("Cerveza", "5000.0000"), "3"));
        var lineId = LineId(sale, 0);

        var response = await TrySplitAsync(till.Client, sale, [Part((lineId, "1.5")), Part((lineId, "1.5"))]);

        Assert.Equal("INVALID_QUANTITY", await ProblemCodeAsync(response, HttpStatusCode.UnprocessableEntity));
        Assert.Equal("DRAFT", await SaleStatusAsync(sale));
    }

    [Fact]
    public async Task Split_WeightLine_AcceptsThreeDecimalsAndRejectsMore()
    {
        var till = await OpenTillAsync();
        var cheese = await NewProductAsync("Queso", "20000.0000", sellBy: "WEIGHT");
        var sale = await SaleWithAsync(till.Client, (cheese, "1.250"));
        var lineId = LineId(sale, 0);

        // More than 3 decimals never gets past the JSON converter (the same 400 as every quantity of the API).
        var bad = await TrySplitAsync(till.Client, sale, [Part((lineId, "0.1234")), Part((lineId, "1.1266"))]);
        Assert.Equal("VALIDATION_FAILED", await ProblemCodeAsync(bad, HttpStatusCode.BadRequest));

        var children = await SplitAsync(till.Client, sale, Part((lineId, "0.500")), Part((lineId, "0.750")));
        Assert.Equal(10000m, Total(children[0]));
        Assert.Equal(15000m, Total(children[1]));
        Assert.Equal("0.500", children[0]["lines"]![0]!["quantity"]!.GetValue<string>());
    }

    [Fact]
    public async Task Split_WithWrongNumberOfPartsOrAnEmptyPart_ReturnsValidationFailed()
    {
        var till = await OpenTillAsync();
        var sale = await SaleWithAsync(till.Client, (await PlainProductAsync("Cerveza", "5000.0000"), "12"));
        var lineId = LineId(sale, 0);

        var one = await TrySplitAsync(till.Client, sale, [Part((lineId, "12"))]);
        var eleven = await TrySplitAsync(till.Client, sale, [.. Enumerable.Range(0, 11).Select(_ => Part((lineId, "1")))]);
        var empty = await TrySplitAsync(till.Client, sale, [Part((lineId, "12")), Part()]);
        var unknown = await TrySplitAsync(till.Client, sale, [Part((lineId, "6")), Part((Guid.NewGuid(), "6"))]);

        foreach (var response in new[] { one, eleven, empty, unknown })
        {
            Assert.Equal("VALIDATION_FAILED", (await ReadAsync(response))["code"]!.GetValue<string>());
        }

        Assert.Equal("DRAFT", await SaleStatusAsync(sale));
    }

    [Fact]
    public async Task Split_IntoTenParts_Works()
    {
        var till = await OpenTillAsync();
        var sale = await SaleWithAsync(till.Client, (await PlainProductAsync("Cerveza", "5000.0000"), "10"));
        var lineId = LineId(sale, 0);

        var children = await SplitAsync(till.Client, sale, [.. Enumerable.Range(0, 10).Select(_ => Part((lineId, "1")))]);

        Assert.Equal(10, children.Length);
        Assert.All(children, child => Assert.Equal(5000m, Total(child)));
    }

    [Fact]
    public async Task Split_WithStaleOrMissingIfMatch_Returns412Or428()
    {
        var till = await OpenTillAsync();
        var sale = await SaleWithAsync(till.Client, (await PlainProductAsync("Cerveza", "5000.0000"), "2"));
        var lineId = LineId(sale, 0);
        object[] parts = [Part((lineId, "1")), Part((lineId, "1"))];

        var stale = await TrySplitAsync(till.Client, sale, parts, version: VersionOf(sale) + 3);
        var missing = await TrySplitAsync(till.Client, sale, parts, withIfMatch: false);

        Assert.Equal("VERSION_MISMATCH", await ProblemCodeAsync(stale, HttpStatusCode.PreconditionFailed));
        Assert.Equal("PRECONDITION_REQUIRED", await ProblemCodeAsync(missing, HttpStatusCode.PreconditionRequired));
        Assert.Equal(1, await CountAsync("sales.sales"));
    }

    [Fact]
    public async Task Split_ReplayedWithTheSameIdempotencyKey_ReturnsTheSameChildrenAndCreatesNothingNew()
    {
        var till = await OpenTillAsync();
        var sale = await SaleWithAsync(till.Client, (await PlainProductAsync("Cerveza", "5000.0000"), "2"));
        var lineId = LineId(sale, 0);
        object[] parts = [Part((lineId, "1")), Part((lineId, "1"))];
        var key = Guid.NewGuid().ToString();

        var first = await OkAsync(await TrySplitAsync(till.Client, sale, parts, key), HttpStatusCode.Created);
        var replay = await OkAsync(await TrySplitAsync(till.Client, sale, parts, key), HttpStatusCode.Created);

        Assert.Equal(
            first["data"]!.AsArray().Select(child => child!["id"]!.GetValue<Guid>()),
            replay["data"]!.AsArray().Select(child => child!["id"]!.GetValue<Guid>()));
        Assert.Equal(3, await CountAsync("sales.sales"));
        Assert.Equal(1, await OutboxCountAsync("sale.split"));

        var other = await TrySplitAsync(till.Client, sale, [Part((lineId, "2")), Part((lineId, "0.5"))], key);
        Assert.Equal("IDEMPOTENCY_CONFLICT", await ProblemCodeAsync(other, HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Split_AfterTheSessionStartedClosing_ReturnsCashSessionClosed()
    {
        var till = await OpenTillAsync();
        var sale = await SaleWithAsync(till.Client, (await PlainProductAsync("Cerveza", "5000.0000"), "2"));
        var lineId = LineId(sale, 0);
        Assert.Equal(HttpStatusCode.OK, (await StartClosingAsync(till.Client, till.SessionId)).StatusCode);

        var response = await TrySplitAsync(till.Client, sale, [Part((lineId, "1")), Part((lineId, "1"))]);

        Assert.Equal("CASH_SESSION_CLOSED", await ProblemCodeAsync(response, HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Complete_ChildSale_DiscountsStockAndCashOfThatChildOnly()
    {
        var till = await OpenTillAsync();
        var (beer, branchId, admin) = await TrackedProductAsync("Cerveza", "5000.0000", "10");
        var burger = await PlainProductAsync("Hamburguesa", "18000.0000");
        var sale = await SaleWithAsync(till.Client, (beer, "3"), (burger, "1"));
        var children = await SplitAsync(till.Client, sale, Part((LineId(sale, 0), "2")), Part((LineId(sale, 0), "1"), (LineId(sale, 1), "1")));

        var first = await CompleteAsync(till.Client, children[0], CashPayment("10000.0000"));

        Assert.Equal("COMPLETED", first["status"]!.GetValue<string>());
        Assert.Equal("A-00000001", first["ticket_number"]!.GetValue<string>());
        Assert.Equal(8m, await StockAsync(branchId, beer.VariantId));
        Assert.Equal(100000m + 10000m, await ExpectedViaApiAsync(admin, till.SessionId));
        Assert.Equal(1, await CountAsync("inventory.stock_movements", $"type = 'SALE' AND source_type = 'SALE' AND source_id = '{IdOf(first)}' AND quantity = -2"));
        Assert.Equal(0, await CountAsync("inventory.stock_movements", $"source_id = '{IdOf(sale)}'"));

        var second = await CompleteAsync(till.Client, children[1], CardPayment("23000.0000"));

        Assert.Equal("A-00000002", second["ticket_number"]!.GetValue<string>());
        Assert.Equal(7m, await StockAsync(branchId, beer.VariantId));
        Assert.Equal(100000m + 10000m, await ExpectedViaApiAsync(admin, till.SessionId));
        Assert.Equal(2, await OutboxCountAsync("sale.completed"));
        Assert.Equal("SPLIT", await SaleStatusAsync(sale));
    }

    [Fact]
    public async Task SplitParent_DoesNotBlockClosingNorAppearInSearchOrTheSessionSummary()
    {
        var till = await OpenTillAsync();
        var product = await PlainProductAsync("Cerveza", "5000.0000");
        var sale = await SaleWithAsync(till.Client, (product, "2"));
        var lineId = LineId(sale, 0);
        var children = await SplitAsync(till.Client, sale, Part((lineId, "1")), Part((lineId, "1")));
        Assert.Equal(HttpStatusCode.OK, (await StartClosingAsync(till.Client, till.SessionId)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await DeclareAsync(till.Client, till.SessionId, "100000.0000", "50000.0000")).StatusCode);

        var blocked = await (await CloseAsync(till.Client, till.SessionId)).Content.ReadAsStringAsync();
        var blockingIds = (await WithScopeAsync(sp => sp.GetRequiredService<ISalesSessionProbe>().GetBlockingSalesAsync(till.SessionId))).OpenSaleIds;

        Assert.Contains("OPEN_SALES_PENDING", blocked);
        Assert.Equal(children.Select(child => IdOf(child)).Order(), blockingIds.Order());
        Assert.DoesNotContain(IdOf(sale), blockingIds);
        var summary = await WithScopeAsync(sp => sp.GetRequiredService<ISalesSessionSummaryQuery>().GetAsync(till.SessionId));
        Assert.Equal(0, summary.SalesCount);
        Assert.Equal(0m, summary.GrossTotal);
        Assert.Empty((await GetOkAsync(till.Client, "/api/v1/sales"))["data"]!.AsArray());
        Assert.Empty((await GetOkAsync(till.Client, "/api/v1/sales?status=SPLIT"))["data"]!.AsArray());
        var facts = await WithScopeAsync(async sp =>
        {
            var found = new List<SaleFactRecord>();
            await foreach (var fact in sp.GetRequiredService<ISalesFactsSource>().StreamCompletedAsync(DateTimeOffset.UnixEpoch, DateTimeOffset.UtcNow.AddYears(1)))
            {
                found.Add(fact);
            }

            return found;
        });
        Assert.Empty(facts);
    }

    [Fact]
    public async Task SplitFamily_WhenEveryChildIsCompleted_LetsTheSessionClose()
    {
        var till = await OpenTillAsync();
        var product = await PlainProductAsync("Cerveza", "5000.0000");
        var sale = await SaleWithAsync(till.Client, (product, "2"));
        var lineId = LineId(sale, 0);
        var children = await SplitAsync(till.Client, sale, Part((lineId, "1")), Part((lineId, "1")));
        foreach (var child in children)
        {
            await CompleteAsync(till.Client, child, CashPayment("5000.0000"));
        }

        Assert.Equal(HttpStatusCode.OK, (await StartClosingAsync(till.Client, till.SessionId)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await DeclareAsync(till.Client, till.SessionId, "110000.0000", "50000.0000")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await CloseAsync(till.Client, till.SessionId)).StatusCode);
        var summary = await WithScopeAsync(sp => sp.GetRequiredService<ISalesSessionSummaryQuery>().GetAsync(till.SessionId));
        Assert.Equal(2, summary.SalesCount);
        Assert.Equal(10000m, summary.GrossTotal);
    }

    [Fact]
    public async Task Purge_StaleChildrenOfASplit_AreDiscardedAndTheParentIsLeftAlone()
    {
        var till = await OpenTillAsync();
        var sale = await SaleWithAsync(till.Client, (await PlainProductAsync("Cerveza", "5000.0000"), "2"));
        var lineId = LineId(sale, 0);
        await SplitAsync(till.Client, sale, Part((lineId, "1")), Part((lineId, "1")));

        Clock.Advance(TimeSpan.FromHours(30));
        await WithScopeAsync(async sp => await sp.GetServices<IScheduledJob>().Single(job => job.Name == "sales.draft-purge").ExecuteAsync(CancellationToken.None));

        Assert.Equal("SPLIT", await SaleStatusAsync(sale));
        Assert.Equal(2, await CountAsync("sales.sales", "status = 'DISCARDED'"));
    }
}
