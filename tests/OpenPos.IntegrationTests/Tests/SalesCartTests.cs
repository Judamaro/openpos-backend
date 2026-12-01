// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>POS-01: the cart of a DRAFT sale (creation, lines, quantities, price override, optimistic concurrency, discard).</summary>
[Collection(ApiCollection.Name)]
public sealed class SalesCartTests(OpenPosFixture fixture) : SalesTestBase(fixture)
{
    // ----- creation -------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task CreateSale_WithoutOpenCashSession_ReturnsNoOpenCashSession()
    {
        var cashier = await CreateCashierClientAsync();

        var response = await cashier.Client.PostAsJsonAsync("/api/v1/sales", new { }, Json);

        Assert.Equal((HttpStatusCode.Conflict, "NO_OPEN_CASH_SESSION"), (await FailureAsync(response)));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM sales.sales")));
    }

    [Fact]
    public async Task CreateSale_WithOpenSession_StoresContextAndPricingSnapshots()
    {
        var till = await OpenTillAsync();

        var response = await till.Client.PostAsJsonAsync("/api/v1/sales", new { }, Json);
        var sale = await OkAsync(response, HttpStatusCode.Created);

        Assert.Equal($"/api/v1/sales/{IdOf(sale)}", response.Headers.Location!.ToString());
        Assert.Equal("\"1\"", response.Headers.ETag!.Tag);
        Assert.Equal("DRAFT", sale["status"]!.GetValue<string>());
        Assert.Null(sale["ticket_number"]);
        Assert.Equal("Consumidor final", sale["customer"]!["display_name"]!.GetValue<string>());
        Assert.Equal("COP", sale["currency"]!.GetValue<string>());
        Assert.Equal(1, sale["engine_version"]!.GetValue<int>());
        Assert.Empty(sale["lines"]!.AsArray());
        Assert.Equal(0m, Total(sale));

        Assert.Equal(till.BranchId, (await ScalarAsync<Guid>("SELECT branch_id FROM sales.sales WHERE id = @id", ("id", IdOf(sale)))));
        Assert.Equal(till.RegisterId, (await ScalarAsync<Guid>("SELECT register_id FROM sales.sales WHERE id = @id", ("id", IdOf(sale)))));
        Assert.Equal(till.TerminalId, (await ScalarAsync<Guid>("SELECT terminal_id FROM sales.sales WHERE id = @id", ("id", IdOf(sale)))));
        Assert.Equal(till.SessionId, (await ScalarAsync<Guid>("SELECT cash_session_id FROM sales.sales WHERE id = @id", ("id", IdOf(sale)))));
        Assert.Equal(till.User.Id, (await ScalarAsync<Guid>("SELECT cashier_id FROM sales.sales WHERE id = @id", ("id", IdOf(sale)))));
        Assert.True((await ScalarAsync<bool>("SELECT prices_include_tax_snapshot FROM sales.sales WHERE id = @id", ("id", IdOf(sale)))));
        Assert.Equal("HALF_UP", (await ScalarAsync<string>("SELECT rounding_mode_snapshot FROM sales.sales WHERE id = @id", ("id", IdOf(sale)))));
    }

    [Fact]
    public async Task AddLine_WithLuhnValidEan13Code_IsNotMistakenForACardNumber()
    {
        // 7701234560072 is a valid EAN-13 (check digit 2) whose 13 digits also pass the Luhn check, so the PAN scanner would flag it
        // as a card number unless AddSaleLineCommand.Code is exempt from the scan.
        const string ean = "7701234560072";
        var till = await OpenTillAsync();
        var product = await NewProductAsync("Luhn-valid EAN", barcodes: [ean]);
        var sale = await NewSaleAsync(till.Client);

        var updated = await OkAsync(await TryAddLineAsync(till.Client, sale, new { code = ean }));

        var line = Assert.Single(updated["lines"]!.AsArray());
        Assert.Equal(product.VariantId, line!["variant_id"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task CreateSale_WithClientChosenId_KeepsItAndRejectsReuse()
    {
        var till = await OpenTillAsync();
        var id = Guid.CreateVersion7();

        var sale = await NewSaleAsync(till.Client, id);
        Assert.Equal(id, IdOf(sale));

        var again = await till.Client.PostAsJsonAsync("/api/v1/sales", new { id }, Json);
        Assert.Equal("VALIDATION_FAILED", (await FailureAsync(again)).Code);
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM sales.sales")));
    }

    [Fact]
    public async Task CreateSale_WithSameIdempotencyKey_ReturnsOriginalSale()
    {
        var till = await OpenTillAsync();
        var key = Guid.NewGuid().ToString();

        var first = await OkAsync(await PostAsync(till.Client, "/api/v1/sales", new { }, null, key), HttpStatusCode.Created);
        var second = await OkAsync(await PostAsync(till.Client, "/api/v1/sales", new { }, null, key), HttpStatusCode.Created);

        Assert.Equal(IdOf(first), IdOf(second));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM sales.sales")));
    }

    [Fact]
    public async Task CreateSale_WithCustomerAndOfflineOrigin_StoresThem()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var customer = await CreatedAsync(admin, "/api/v1/customers", new { full_name = "Ana Perez", type = "PERSON" });
        var clientTime = DateTimeOffset.UtcNow.AddMinutes(-3);

        var sale = await NewSaleAsync(till.Client, extra: new { customer_id = customer["id"]!.GetValue<Guid>(), offline_origin = true, client_created_at = clientTime });

        Assert.Equal("Ana Perez", sale["customer"]!["display_name"]!.GetValue<string>());
        Assert.True(sale["offline_origin"]!.GetValue<bool>());
        Assert.Equal(clientTime, DateTimeOffset.Parse(sale["client_created_at"]!.GetValue<string>()));

        var unknown = await till.Client.PostAsJsonAsync("/api/v1/sales", new { customer_id = Guid.NewGuid() }, Json);
        Assert.Equal((HttpStatusCode.NotFound, "NOT_FOUND"), (await FailureAsync(unknown)));
    }

    [Fact]
    public async Task CreateSale_WhenSessionIsClosing_ReturnsCashSessionClosed()
    {
        var till = await OpenTillAsync();
        Assert.Equal(HttpStatusCode.OK, (await StartClosingAsync(till.Client, till.SessionId)).StatusCode);

        var response = await till.Client.PostAsJsonAsync("/api/v1/sales", new { }, Json);

        Assert.Equal((HttpStatusCode.Conflict, "CASH_SESSION_CLOSED"), (await FailureAsync(response)));
    }

    [Fact]
    public async Task CreateSale_ByOtherCashierInUnsharedSession_ReturnsForbidden()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var (_, deviceToken) = await PairTerminalAsync(admin, till.RegisterId, "Segunda terminal");
        var other = await CreateUserAsync("cajero");
        var client = NewClient();
        client.DefaultRequestHeaders.Add("X-Device-Token", deviceToken);
        var login = await client.PostAsJsonAsync("/api/v1/auth/pin-login", new { username = other.Username, pin = other.Pin }, Json);
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", (await ReadAsync(login))["access_token"]!.GetValue<string>());

        var response = await client.PostAsJsonAsync("/api/v1/sales", new { }, Json);

        Assert.Equal("FORBIDDEN", (await FailureAsync(response)).Code);
    }

    [Fact]
    public async Task CreateSale_WithoutTerminal_ReturnsNoOpenCashSession()
    {
        var admin = await CreateAdminClientAsync();

        var response = await admin.PostAsJsonAsync("/api/v1/sales", new { }, Json);

        Assert.Equal((HttpStatusCode.Conflict, "NO_OPEN_CASH_SESSION"), (await FailureAsync(response)));
    }

    [Fact]
    public async Task GetSale_WithUnknownIdOrMissingPermission_ReturnsNotFoundOrForbidden()
    {
        var till = await OpenTillAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await till.Client.GetAsync($"/api/v1/sales/{Guid.NewGuid()}")).StatusCode);

        var reader = CreateAuthenticatedClient("catalog.read");
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync($"/api/v1/sales/{Guid.NewGuid()}")).StatusCode);
    }

    // ----- lines ----------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task AddLine_ScanningSameProductTwice_LeavesOneLineWithQuantityTwo()
    {
        var till = await OpenTillAsync();
        var gaseosa = await NewProductAsync("Gaseosa", "3500.0000", barcodes: ["7701234567897"]);
        var sale = await NewSaleAsync(till.Client);

        sale = await OkAsync(await TryAddLineAsync(till.Client, sale, new { code = "7701234567897" }));
        sale = await OkAsync(await TryAddLineAsync(till.Client, sale, new { code = "7701234567897" }));

        Assert.Single(sale["lines"]!.AsArray());
        Assert.Equal(2m, Dec(sale["lines"]![0]!["quantity"]));
        Assert.Equal(gaseosa.VariantId, sale["lines"]![0]!["variant_id"]!.GetValue<Guid>());
        Assert.Equal(7000m, Total(sale));
        Assert.Equal(3, VersionOf(sale));

        // By SKU and by variant id it is the same line.
        sale = await OkAsync(await TryAddLineAsync(till.Client, sale, new { code = gaseosa.Sku }));
        sale = await OkAsync(await TryAddLineAsync(till.Client, sale, new { variant_id = gaseosa.VariantId, quantity = "2" }));
        Assert.Single(sale["lines"]!.AsArray());
        Assert.Equal(5m, Dec(sale["lines"]![0]!["quantity"]));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM sales.sale_lines")));
    }

    [Fact]
    public async Task AddLine_AfterCatalogPriceChange_KeepsSnapshots()
    {
        var till = await OpenTillAsync();
        var product = await NewProductAsync("Gaseosa 350 ml", "3500.0000");
        var sale = await AddAsync(till.Client, await NewSaleAsync(till.Client), product);

        var line = sale["lines"]![0]!;
        Assert.Equal(product.Sku, line["sku"]!.GetValue<string>());
        Assert.Contains("Gaseosa 350 ml", line["name"]!.GetValue<string>());
        Assert.Equal(3500m, Dec(line["unit_price"]));
        Assert.False(line["unit_price_overridden"]!.GetValue<bool>());
        Assert.Equal(1, line["line_no"]!.GetValue<int>());

        // Changing the catalog price later does not touch the sale.
        var admin = await CreateAdminClientAsync();
        var price = await PutAsync(admin, $"/api/v1/variants/{product.VariantId}/price", new { price = "9000.0000" }, "\"1\"");
        Assert.Equal(HttpStatusCode.OK, price.StatusCode);
        Assert.Equal(3500m, Dec((await GetSaleAsync(till.Client, sale))["lines"]![0]!["unit_price"]));
        Assert.Equal(3500m, (await ScalarAsync<decimal>("SELECT unit_price FROM sales.sale_lines WHERE sale_id = @id", ("id", IdOf(sale)))));
        Assert.Equal(product.Sku, (await ScalarAsync<string>("SELECT sku_snapshot FROM sales.sale_lines WHERE sale_id = @id", ("id", IdOf(sale)))));
    }

    [Fact]
    public async Task UpdateLine_WithQuantityChangeOrZero_UpdatesOrRemovesLine()
    {
        var till = await OpenTillAsync();
        var a = await NewProductAsync("Arroz", "2000.0000");
        var b = await NewProductAsync("Aceite", "12000.0000");
        var sale = await NewSaleAsync(till.Client);
        sale = await AddAsync(till.Client, sale, a, "2");
        sale = await AddAsync(till.Client, sale, b);
        Assert.Equal(2, sale["lines"]!.AsArray().Count);
        Assert.Equal(16000m, Total(sale));

        var changed = await OkAsync(await TryPatchLineAsync(till.Client, sale, LineId(sale, 0), new { quantity = "5" }));
        Assert.Equal(22000m, Total(changed));

        var removed = await OkAsync(await TryPatchLineAsync(till.Client, changed, LineId(changed, 0), new { quantity = "0" }));
        Assert.Single(removed["lines"]!.AsArray());
        Assert.Equal(12000m, Total(removed));

        var deleted = await OkAsync(await SendVersionedAsync(till.Client, HttpMethod.Delete, $"/api/v1/sales/{IdOf(removed)}/lines/{LineId(removed, 0)}", VersionOf(removed)));
        Assert.Empty(deleted["lines"]!.AsArray());
        Assert.Equal(0m, Total(deleted));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM sales.sale_lines")));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM sales.sale_line_taxes")));
    }

    [Theory]
    [InlineData("1.5", "UNIT")]
    [InlineData("0", "UNIT")]
    [InlineData("100000", "UNIT")]
    [InlineData("99999.5", "WEIGHT")]
    public async Task AddLine_WithInvalidQuantity_ReturnsInvalidQuantity(string quantity, string sellBy)
    {
        var till = await OpenTillAsync();
        var product = await NewProductAsync("Producto " + sellBy, sellBy: sellBy);
        var sale = await NewSaleAsync(till.Client);

        var response = await TryAddLineAsync(till.Client, sale, new { variant_id = product.VariantId, quantity });

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "INVALID_QUANTITY"), (await FailureAsync(response)));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM sales.sale_lines")));
    }

    [Fact]
    public async Task AddLine_WithWeightProduct_AcceptsUpToThreeDecimals()
    {
        var till = await OpenTillAsync();
        var queso = await NewProductAsync("Queso", "30000.0000", sellBy: "WEIGHT");
        var sale = await NewSaleAsync(till.Client);

        sale = await OkAsync(await TryAddLineAsync(till.Client, sale, new { variant_id = queso.VariantId, quantity = "0.355" }));

        Assert.Equal(0.355m, Dec(sale["lines"]![0]!["quantity"]));
        Assert.Equal(10650m, Total(sale));
        var tooPrecise = await TryAddLineAsync(till.Client, sale, new { variant_id = queso.VariantId, quantity = "0.3551" });
        Assert.Contains(tooPrecise.StatusCode, new[] { HttpStatusCode.BadRequest, HttpStatusCode.UnprocessableEntity });
    }

    [Fact]
    public async Task AddLine_WithScaleBarcode_UsesEmbeddedWeight()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var queso = await CreatedAsync(admin, "/api/v1/products", new { name = "Queso", sell_by = "WEIGHT", variant = new { price = "30000", barcodes = new[] { new { code = "2512345", symbology = "INTERNAL" } } } });
        var sale = await NewSaleAsync(till.Client);

        // 1.250 kg embedded.
        sale = await OkAsync(await TryAddLineAsync(till.Client, sale, new { code = WithCheckDigit("251234501250") }));
        Assert.Equal(1.25m, Dec(sale["lines"]![0]!["quantity"]));
        Assert.Equal(37500m, Total(sale));
        Assert.Equal(queso["variant"]!["id"]!.GetValue<Guid>(), sale["lines"]![0]!["variant_id"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task AddLine_WithUnknownCodeInactiveVariantOrNoIdentifier_ReturnsErrors()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var archived = await CreateProductAsync(admin, "Viejo");
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/v1/products/{archived["id"]!.GetValue<Guid>()}/archive", null)).StatusCode);
        var sale = await NewSaleAsync(till.Client);

        Assert.Equal((HttpStatusCode.NotFound, "CODE_NOT_FOUND"), (await FailureAsync(await TryAddLineAsync(till.Client, sale, new { code = "000-no-existe" }))));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "VARIANT_INACTIVE"), (await FailureAsync(await TryAddLineAsync(till.Client, sale, new { variant_id = archived["variant"]!["id"]!.GetValue<Guid>() }))));
        Assert.Equal((HttpStatusCode.NotFound, "NOT_FOUND"), (await FailureAsync(await TryAddLineAsync(till.Client, sale, new { variant_id = Guid.NewGuid() }))));
        Assert.Equal("VALIDATION_FAILED", (await FailureAsync(await TryAddLineAsync(till.Client, sale, new { quantity = "1" }))).Code);
        Assert.Equal("VALIDATION_FAILED", (await FailureAsync(await TryAddLineAsync(till.Client, sale, new { variant_id = Guid.NewGuid(), code = "x" }))).Code);
    }

    [Fact]
    public async Task AddLine_Beyond500Lines_ReturnsLineLimitExceeded()
    {
        var till = await OpenTillAsync("supervisor");
        var product = await NewProductAsync("Chicle", "100.0000");
        var sale = await NewSaleAsync(till.Client);

        // Each line has its own price (a supervisor may override), so none of them merges.
        for (var i = 0; i < 500; i++)
        {
            sale = await OkAsync(await TryAddLineAsync(till.Client, sale, new { variant_id = product.VariantId, quantity = "1", unit_price = (101 + i).ToString() + ".0000" }));
        }

        Assert.Equal(500, sale["lines"]!.AsArray().Count);
        Assert.Equal(Enumerable.Range(101, 500).Sum(value => (decimal)value), Total(sale));

        var over = await TryAddLineAsync(till.Client, sale, new { variant_id = product.VariantId, quantity = "1", unit_price = "9999.0000" });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "LINE_LIMIT_EXCEEDED"), (await FailureAsync(over)));

        // The same product at the price of an existing line merges, so it still works at the limit.
        var merged = await OkAsync(await TryAddLineAsync(till.Client, sale, new { variant_id = product.VariantId, quantity = "1", unit_price = "105.0000" }));
        Assert.Equal(500, merged["lines"]!.AsArray().Count);
        Assert.Equal(2m, Dec(merged["lines"]![4]!["quantity"]));
        Assert.Equal(500, (await ScalarAsync<long>("SELECT count(*) FROM sales.sale_lines WHERE sale_id = @id", ("id", IdOf(sale)))));
        Assert.Equal(500, (await GetSaleAsync(till.Client, merged))["lines"]!.AsArray().Count);
    }

    // ----- price override -------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task UpdateLine_PriceByCashier_NeedsSupervisorOverrideAndIsAudited()
    {
        var till = await OpenTillAsync();
        var (_, supervisor) = await CreateSupervisorClientAsync();
        var product = await NewProductAsync("Gaseosa", "3500.0000");
        var sale = await AddAsync(till.Client, await NewSaleAsync(till.Client), product);

        var denied = await TryPatchLineAsync(till.Client, sale, LineId(sale, 0), new { unit_price = "3000.0000" });
        Assert.Equal((HttpStatusCode.Forbidden, "FORBIDDEN"), (await FailureAsync(denied)));
        Assert.Equal(3500m, Dec((await GetSaleAsync(till.Client, sale))["lines"]![0]!["unit_price"]));
        Assert.Equal(0, (await AuditCountAsync("sale.line.unit_price_overridden")));

        var token = await RequestOverrideAsync(till.Client, supervisor.Username, supervisor.Pin!, "sales.price.override");
        var changed = await OkAsync(await TryPatchLineAsync(till.Client, sale, LineId(sale, 0), new { unit_price = "3000.0000" }, token));

        Assert.Equal(3000m, Dec(changed["lines"]![0]!["unit_price"]));
        Assert.True(changed["lines"]![0]!["unit_price_overridden"]!.GetValue<bool>());
        Assert.Equal(3000m, Total(changed));
        Assert.Equal(1, (await AuditCountAsync("sale.line.unit_price_overridden")));
        Assert.Equal(supervisor.Id, (await ScalarAsync<Guid>("SELECT authorized_by FROM platform.audit_log WHERE action = 'sale.line.unit_price_overridden'")));

        // The token is single use.
        var reused = await TryPatchLineAsync(till.Client, changed, LineId(changed, 0), new { unit_price = "2500.0000" }, token);
        Assert.Equal("OVERRIDE_INVALID", (await FailureAsync(reused)).Code);
    }

    [Fact]
    public async Task UpdateLine_PriceBySupervisor_NeedsNoToken()
    {
        var till = await OpenTillAsync("supervisor");
        var product = await NewProductAsync("Gaseosa", "3500.0000");
        var sale = await AddAsync(till.Client, await NewSaleAsync(till.Client), product);

        var same = await OkAsync(await TryPatchLineAsync(till.Client, sale, LineId(sale, 0), new { unit_price = "3500.0000" }));
        Assert.False(same["lines"]![0]!["unit_price_overridden"]!.GetValue<bool>());

        var changed = await OkAsync(await TryPatchLineAsync(till.Client, same, LineId(same, 0), new { unit_price = "4000.0000" }));
        Assert.Equal(4000m, Dec(changed["lines"]![0]!["unit_price"]));
        Assert.True(changed["lines"]![0]!["unit_price_overridden"]!.GetValue<bool>());
    }

    [Fact]
    public async Task AddLine_WithPriceOverride_CreatesSeparateLine()
    {
        var till = await OpenTillAsync("supervisor");
        var product = await NewProductAsync("Gaseosa", "3500.0000");
        var sale = await AddAsync(till.Client, await NewSaleAsync(till.Client), product);

        sale = await OkAsync(await TryAddLineAsync(till.Client, sale, new { variant_id = product.VariantId, quantity = "1", unit_price = "3000.0000" }));

        Assert.Equal(2, sale["lines"]!.AsArray().Count);
        Assert.Equal(6500m, Total(sale));
        Assert.True(sale["lines"]![1]!["unit_price_overridden"]!.GetValue<bool>());
    }

    [Fact]
    public async Task UpdateLine_ToZeroPrice_RequiresAllowZeroPrice()
    {
        var till = await OpenTillAsync("supervisor");
        var normal = await NewProductAsync("Gaseosa", "3500.0000");
        var free = await NewProductAsync("Obsequio", "1000.0000", allowZeroPrice: true);
        var sale = await AddAsync(till.Client, await NewSaleAsync(till.Client), normal);
        sale = await AddAsync(till.Client, sale, free);

        var denied = await TryPatchLineAsync(till.Client, sale, LineId(sale, 0), new { unit_price = "0" });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "ZERO_PRICE_NOT_ALLOWED"), (await FailureAsync(denied)));

        var allowed = await OkAsync(await TryPatchLineAsync(till.Client, sale, LineId(sale, 1), new { unit_price = "0" }));
        Assert.Equal(3500m, Total(allowed));
    }

    [Fact]
    public async Task UpdateLine_WithNote_SetsClearsAndStopsMerging()
    {
        var till = await OpenTillAsync();
        var product = await NewProductAsync("Hamburguesa", "15000.0000");
        var sale = await AddAsync(till.Client, await NewSaleAsync(till.Client), product);

        sale = await OkAsync(await TryPatchLineAsync(till.Client, sale, LineId(sale, 0), new { note = "sin cebolla" }));
        Assert.Equal("sin cebolla", sale["lines"]![0]!["note"]!.GetValue<string>());
        sale = await AddAsync(till.Client, sale, product);
        Assert.Equal(2, sale["lines"]!.AsArray().Count);

        sale = await OkAsync(await TryPatchLineAsync(till.Client, sale, LineId(sale, 0), new { note = (string?)null }));
        Assert.Null(sale["lines"]![0]!["note"]);
        Assert.Equal("VALIDATION_FAILED", (await FailureAsync(await TryPatchLineAsync(till.Client, sale, LineId(sale, 0), new { }))).Code);
    }

    [Fact]
    public async Task RemoveLine_AfterPreBillPrinted_NeedsRemoveAfterPrintPermission()
    {
        var till = await OpenTillAsync();
        var (_, supervisor) = await CreateSupervisorClientAsync();
        var product = await NewProductAsync("Gaseosa", "3500.0000");
        var sale = await AddAsync(till.Client, await NewSaleAsync(till.Client), product);
        await ExecuteSqlAsync("UPDATE sales.sales SET pre_bill_printed_at = now() WHERE id = @id", ("id", IdOf(sale)));

        var denied = await SendVersionedAsync(till.Client, HttpMethod.Delete, $"/api/v1/sales/{IdOf(sale)}/lines/{LineId(sale, 0)}", VersionOf(sale));
        Assert.Equal((HttpStatusCode.Forbidden, "FORBIDDEN"), (await FailureAsync(denied)));

        var token = await RequestOverrideAsync(till.Client, supervisor.Username, supervisor.Pin!, "sales.line.remove_after_print");
        var removed = await OkAsync(await SendVersionedAsync(till.Client, HttpMethod.Delete, $"/api/v1/sales/{IdOf(sale)}/lines/{LineId(sale, 0)}", VersionOf(sale), null, token));

        Assert.Empty(removed["lines"]!.AsArray());
        Assert.Equal(1, (await AuditCountAsync("sale.line.removed_after_print")));
    }

    // ----- optimistic concurrency ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Mutate_WithoutOrWithStaleIfMatch_Returns428Or412()
    {
        var till = await OpenTillAsync();
        var product = await NewProductAsync("Gaseosa");
        var sale = await NewSaleAsync(till.Client);

        var missing = await SendVersionedAsync(till.Client, HttpMethod.Post, $"/api/v1/sales/{IdOf(sale)}/lines", 1, new { variant_id = product.VariantId }, withIfMatch: false);
        Assert.Equal((HttpStatusCode.PreconditionRequired, "PRECONDITION_REQUIRED"), (await FailureAsync(missing)));

        var added = await AddAsync(till.Client, sale, product);
        var stale = await TryAddLineAsync(till.Client, sale, new { variant_id = product.VariantId });
        Assert.Equal((HttpStatusCode.PreconditionFailed, "VERSION_MISMATCH"), (await FailureAsync(stale)));

        foreach (var (method, url) in new[]
        {
            (HttpMethod.Post, $"/api/v1/sales/{IdOf(added)}/discard"),
            (HttpMethod.Post, $"/api/v1/sales/{IdOf(added)}/customer"),
            (HttpMethod.Delete, $"/api/v1/sales/{IdOf(added)}/discount"),
        })
        {
            var noHeader = await SendVersionedAsync(till.Client, method, url, 0, new { customer_id = Guid.NewGuid() }, withIfMatch: false);
            Assert.Equal(HttpStatusCode.PreconditionRequired, noHeader.StatusCode);
        }

        Assert.Equal("DRAFT", (await ScalarAsync<string>("SELECT status FROM sales.sales WHERE id = @id", ("id", IdOf(sale)))));
    }

    [Fact]
    public async Task UpdateLine_TwoConcurrentCallsWithSameVersion_OneSucceedsOneGets412()
    {
        var till = await OpenTillAsync();
        var product = await NewProductAsync("Gaseosa", "3500.0000");
        var sale = await AddAsync(till.Client, await NewSaleAsync(till.Client), product);
        var lineId = LineId(sale, 0);

        for (var round = 0; round < 3; round++)
        {
            var before = await GetSaleAsync(till.Client, sale);
            var calls = await Task.WhenAll(
                TryPatchLineAsync(till.Client, before, lineId, new { quantity = "3" }),
                TryPatchLineAsync(till.Client, before, lineId, new { quantity = "4" }));

            Assert.Equal(1, calls.Count(httpResponse => httpResponse.StatusCode == HttpStatusCode.OK));
            Assert.Equal(1, calls.Count(httpResponse => httpResponse.StatusCode == HttpStatusCode.PreconditionFailed));
            var failed = calls.Single(httpResponse => httpResponse.StatusCode == HttpStatusCode.PreconditionFailed);
            Assert.Equal("VERSION_MISMATCH", (await CodeOf(failed)));
            Assert.Equal(VersionOf(before) + 1, (await GetSaleAsync(till.Client, sale))["version"]!.GetValue<int>());
        }
    }

    // ----- customer and discard --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task SetCustomer_WithKnownOrUnknownCustomer_AssignsOrRejects()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var ana = await CreatedAsync(admin, "/api/v1/customers", new { full_name = "Ana Perez", type = "PERSON" });
        var sale = await NewSaleAsync(till.Client);

        var assigned = await OkAsync(await SendVersionedAsync(till.Client, HttpMethod.Post, $"/api/v1/sales/{IdOf(sale)}/customer", VersionOf(sale), new { customer_id = ana["id"]!.GetValue<Guid>() }));
        Assert.Equal("Ana Perez", assigned["customer"]!["display_name"]!.GetValue<string>());
        Assert.Equal(2, VersionOf(assigned));

        var unknown = await SendVersionedAsync(till.Client, HttpMethod.Post, $"/api/v1/sales/{IdOf(sale)}/customer", VersionOf(assigned), new { customer_id = Guid.NewGuid() });
        Assert.Equal((HttpStatusCode.NotFound, "NOT_FOUND"), (await FailureAsync(unknown)));
        var missing = await SendVersionedAsync(till.Client, HttpMethod.Post, $"/api/v1/sales/{IdOf(sale)}/customer", VersionOf(assigned), new { });
        Assert.Equal("VALIDATION_FAILED", (await FailureAsync(missing)).Code);
    }

    [Fact]
    public async Task Discard_OnDraft_PublishesEventAndFreezesCart()
    {
        var till = await OpenTillAsync();
        var product = await NewProductAsync("Gaseosa");
        var sale = await AddAsync(till.Client, await NewSaleAsync(till.Client), product);

        var discarded = await OkAsync(await SendVersionedAsync(till.Client, HttpMethod.Post, $"/api/v1/sales/{IdOf(sale)}/discard", VersionOf(sale)));

        Assert.Equal("DISCARDED", discarded["status"]!.GetValue<string>());
        Assert.Equal(1, (await OutboxCountAsync("sale.discarded")));
        var payload = await ScalarAsync<string>("SELECT payload::text FROM platform.outbox WHERE type = 'sale.discarded'");
        Assert.Equal("MANUAL", JsonNode.Parse(payload!)!["reason"]!.GetValue<string>());

        Assert.Equal((HttpStatusCode.Conflict, "SALE_NOT_EDITABLE"), (await FailureAsync(await TryAddLineAsync(till.Client, discarded, new { variant_id = product.VariantId }))));
        Assert.Equal("SALE_NOT_EDITABLE", (await FailureAsync(await TryPatchLineAsync(till.Client, discarded, LineId(discarded, 0), new { quantity = "2" }))).Code);
        Assert.Equal("SALE_NOT_EDITABLE", (await FailureAsync(await TryDocumentDiscountAsync(till.Client, discarded, "PERCENT", "1"))).Code);
        Assert.Equal("SALE_NOT_EDITABLE", (await FailureAsync(await SendVersionedAsync(till.Client, HttpMethod.Post, $"/api/v1/sales/{IdOf(sale)}/discard", VersionOf(discarded)))).Code);
    }

    // ----- cash session closing --------------------------------------------------------------------------------------------------

    [Fact]
    public async Task CloseSession_WithOpenDraft_ReturnsOpenSalesPendingUntilDiscarded()
    {
        var till = await OpenTillAsync();
        var sale = await NewSaleAsync(till.Client);
        Assert.Equal(HttpStatusCode.OK, (await StartClosingAsync(till.Client, till.SessionId)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await DeclareAsync(till.Client, till.SessionId, "100000.0000", "50000.0000")).StatusCode);

        var blocked = await CloseAsync(till.Client, till.SessionId);
        Assert.Equal((HttpStatusCode.Conflict, "OPEN_SALES_PENDING"), (await FailureAsync(blocked)));

        Assert.Equal(HttpStatusCode.OK, (await SendVersionedAsync(till.Client, HttpMethod.Post, $"/api/v1/sales/{IdOf(sale)}/discard", VersionOf(sale))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await CloseAsync(till.Client, till.SessionId)).StatusCode);
    }

    [Fact]
    public async Task GetBlockingSales_WithOpenDrafts_ListsThem()
    {
        var till = await OpenTillAsync();
        var a = await NewSaleAsync(till.Client);
        var b = await NewSaleAsync(till.Client);
        var discarded = await NewSaleAsync(till.Client);
        await SendVersionedAsync(till.Client, HttpMethod.Post, $"/api/v1/sales/{IdOf(discarded)}/discard", VersionOf(discarded));

        var blocking = await WithScopeAsync(sp => sp.GetRequiredService<OpenPos.Modules.Sales.Contracts.ISalesSessionProbe>().GetBlockingSalesAsync(till.SessionId));

        Assert.Equal(new[] { IdOf(a), IdOf(b) }.Order(), blocking.OpenSaleIds.Order());
        Assert.Equal(0, blocking.PendingPayments);
        Assert.True(blocking.IsBlocked);
        Assert.False((await WithScopeAsync(sp => sp.GetRequiredService<OpenPos.Modules.Sales.Contracts.ISalesSessionProbe>().GetBlockingSalesAsync(Guid.NewGuid()))).IsBlocked);
    }
}
