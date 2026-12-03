// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>POS-02: park and resume sales, the limit per register, the purge and the closing of the cash session.</summary>
[Collection(ApiCollection.Name)]
public sealed class SalesParkTests(OpenPosFixture fixture) : CheckoutTestBase(fixture)
{
    private Task RunPurgeAsync() => WithScopeAsync(async sp =>
    {
        var job = sp.GetServices<IScheduledJob>().Single(job => job.Name == "sales.draft-purge");
        await job.ExecuteAsync(CancellationToken.None);
    });

    private static Task<HttpResponseMessage> TryParkAsync(HttpClient client, JsonNode sale, string? label = null, int? version = null, bool withIfMatch = true) =>
        SendVersionedAsync(client, HttpMethod.Post, $"/api/v1/sales/{IdOf(sale)}/park", version ?? VersionOf(sale), new { label }, withIfMatch: withIfMatch);

    private static Task<HttpResponseMessage> TryResumeAsync(HttpClient client, JsonNode sale, int? version = null) =>
        SendVersionedAsync(client, HttpMethod.Post, $"/api/v1/sales/{IdOf(sale)}/resume", version ?? VersionOf(sale));

    private async Task<JsonNode> ParkedAsync(HttpClient client, Product product, string? label = null, string quantity = "1")
    {
        var sale = await SaleOfAsync(client, product, quantity);
        return await OkAsync(await TryParkAsync(client, sale, label));
    }

    /// <summary>The owner of a session shared with a second cashier on another terminal of the same register.</summary>
    private async Task<(Till Owner, CashierSession Other)> SharedRegisterAsync()
    {
        var owner = await CreateCashierClientAsync();
        var other = await CreateCashierClientAsync();
        var admin = await CreateAdminClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await PutLatestAsync(admin, $"/api/v1/registers/{owner.RegisterId}/cash-settings", new { allow_shared_session = true })).StatusCode);
        var session = await OpenAsync(owner.Client, owner.RegisterId);
        return (new Till(owner.Client, owner.User, owner.TerminalId, owner.BranchId, owner.RegisterId, IdOf(session)), other);
    }

    [Fact]
    public async Task Park_WithLabel_ParksTheSaleAndListsItWithLabelDateAndTotal()
    {
        var till = await OpenTillAsync();
        var product = await PlainProductAsync("Gaseosa", "3500.0000");
        var sale = await SaleOfAsync(till.Client, product, "2");

        var response = await TryParkAsync(till.Client, sale, "Mesa 4");
        var parked = await OkAsync(response);

        Assert.Equal("PARKED", parked["status"]!.GetValue<string>());
        Assert.Equal("Mesa 4", parked["parked_label"]!.GetValue<string>());
        Assert.Equal(till.User.Id, parked["parked_by"]!.GetValue<Guid>());
        Assert.NotNull(parked["parked_at"]);
        Assert.Equal(VersionOf(sale) + 1, VersionOf(parked));
        Assert.Equal($"\"{VersionOf(parked)}\"", response.Headers.ETag!.Tag);
        Assert.Equal(7000m, Total(parked));

        var list = await GetOkAsync(till.Client, $"/api/v1/sales?status=PARKED&register_id={till.RegisterId}");
        var row = Assert.Single(list["data"]!.AsArray())!;
        Assert.Equal(IdOf(sale), row["id"]!.GetValue<Guid>());
        Assert.Equal("PARKED", row["status"]!.GetValue<string>());
        Assert.Equal("Mesa 4", row["parked_label"]!.GetValue<string>());
        Assert.Equal(7000m, Dec(row["total"]));
        Assert.NotNull(row["parked_at"]);
        Assert.Equal("PARKED", await SaleStatusAsync(sale));
        Assert.Equal(0, await OutboxCountAsync("sale.discarded"));
    }

    [Fact]
    public async Task Park_WithoutLabel_ParksWithNullLabel()
    {
        var till = await OpenTillAsync();
        var sale = await SaleOfAsync(till.Client, await PlainProductAsync("Gaseosa", "3500.0000"));

        var parked = await OkAsync(await TryParkAsync(till.Client, sale));

        Assert.Null(parked["parked_label"]);
        Assert.Equal("PARKED", parked["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task Park_WithoutLines_ReturnsEmptySale()
    {
        var till = await OpenTillAsync();
        var sale = await NewSaleAsync(till.Client);

        var response = await TryParkAsync(till.Client, sale, "vacia");

        Assert.Equal("EMPTY_SALE", await ProblemCodeAsync(response, HttpStatusCode.UnprocessableEntity));
        Assert.Equal("DRAFT", await SaleStatusAsync(sale));
    }

    [Fact]
    public async Task Park_WithLabelOver40Characters_ReturnsValidationFailed()
    {
        var till = await OpenTillAsync();
        var sale = await SaleOfAsync(till.Client, await PlainProductAsync("Gaseosa", "3500.0000"));

        var tooLong = await TryParkAsync(till.Client, sale, new string('x', 41));
        var maxLength = await TryParkAsync(till.Client, sale, new string('x', 40));

        Assert.Equal("VALIDATION_FAILED", (await ReadAsync(tooLong))["code"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.OK, maxLength.StatusCode);
    }

    [Fact]
    public async Task Park_WithStaleOrMissingIfMatch_Returns412Or428()
    {
        var till = await OpenTillAsync();
        var sale = await SaleOfAsync(till.Client, await PlainProductAsync("Gaseosa", "3500.0000"));

        var stale = await TryParkAsync(till.Client, sale, version: VersionOf(sale) + 5);
        var missing = await TryParkAsync(till.Client, sale, withIfMatch: false);

        Assert.Equal("VERSION_MISMATCH", await ProblemCodeAsync(stale, HttpStatusCode.PreconditionFailed));
        Assert.Equal("PRECONDITION_REQUIRED", await ProblemCodeAsync(missing, HttpStatusCode.PreconditionRequired));
        Assert.Equal("DRAFT", await SaleStatusAsync(sale));
    }

    [Fact]
    public async Task ParkedSale_WhenEdited_ReturnsSaleNotEditable()
    {
        var till = await OpenTillAsync();
        var product = await PlainProductAsync("Gaseosa", "3500.0000");
        var parked = await ParkedAsync(till.Client, product);

        var add = await TryAddLineAsync(till.Client, parked, new { variant_id = product.VariantId, quantity = "1" });
        var patch = await TryPatchLineAsync(till.Client, parked, LineId(parked, 0), new { quantity = "3" });
        var discard = await SendVersionedAsync(till.Client, HttpMethod.Post, $"/api/v1/sales/{IdOf(parked)}/discard", VersionOf(parked));
        var complete = await TryCompleteAsync(till.Client, parked, [CashPayment("3500.0000")]);
        var park = await TryParkAsync(till.Client, parked);

        Assert.Equal("SALE_NOT_EDITABLE", await ProblemCodeAsync(add, HttpStatusCode.Conflict));
        Assert.Equal("SALE_NOT_EDITABLE", await ProblemCodeAsync(patch, HttpStatusCode.Conflict));
        Assert.Equal("SALE_NOT_EDITABLE", await ProblemCodeAsync(discard, HttpStatusCode.Conflict));
        Assert.Equal("SALE_NOT_EDITABLE", await ProblemCodeAsync(complete, HttpStatusCode.Conflict));
        Assert.Equal("SALE_NOT_EDITABLE", await ProblemCodeAsync(park, HttpStatusCode.Conflict));
        Assert.Equal("PARKED", await SaleStatusAsync(parked));
    }

    [Fact]
    public async Task Park_TheTwentyFirstSaleOfTheRegister_ReturnsParkedLimitExceeded()
    {
        var till = await OpenTillAsync();
        var product = await PlainProductAsync("Gaseosa", "3500.0000");
        for (var i = 0; i < 20; i++)
        {
            await ParkedAsync(till.Client, product, $"Mesa {i}");
        }

        var extra = await SaleOfAsync(till.Client, product);
        var response = await TryParkAsync(till.Client, extra, "Mesa 21");

        Assert.Equal("PARKED_LIMIT_EXCEEDED", await ProblemCodeAsync(response, HttpStatusCode.UnprocessableEntity));
        Assert.Equal("DRAFT", await SaleStatusAsync(extra));
        Assert.Equal(20, await CountAsync("sales.sales", "status = 'PARKED'"));

        var listed = (await GetOkAsync(till.Client, $"/api/v1/sales?status=PARKED&register_id={till.RegisterId}&limit=5"))["data"]![0]!;
        var first = await GetOkAsync(till.Client, $"/api/v1/sales/{IdOf(listed)}");
        await OkAsync(await TryResumeAsync(till.Client, first));
        var retry = await TryParkAsync(till.Client, await GetSaleAsync(till.Client, extra), "Mesa 21");
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
    }

    [Fact]
    public async Task Park_ConcurrentlyNearTheLimit_NeverExceeds20ParkedSales()
    {
        var till = await OpenTillAsync();
        var product = await PlainProductAsync("Gaseosa", "3500.0000");
        for (var i = 0; i < 15; i++)
        {
            await ParkedAsync(till.Client, product);
        }

        var drafts = new List<JsonNode>();
        for (var i = 0; i < 10; i++)
        {
            drafts.Add(await SaleOfAsync(till.Client, product));
        }

        var responses = await Task.WhenAll(drafts.Select(draft => TryParkAsync(till.Client, draft)));

        Assert.Equal(5, responses.Count(response => response.StatusCode == HttpStatusCode.OK));
        Assert.Equal(5, responses.Count(response => response.StatusCode == HttpStatusCode.UnprocessableEntity));
        Assert.Equal(20, await CountAsync("sales.sales", "status = 'PARKED'"));
    }

    [Fact]
    public async Task Park_LimitIsPerRegister()
    {
        var till = await OpenTillAsync();
        var product = await PlainProductAsync("Gaseosa", "3500.0000");
        for (var i = 0; i < 20; i++)
        {
            await ParkedAsync(till.Client, product);
        }

        var admin = await CreateAdminClientAsync();
        var (other, otherRegisterId) = await CashierOnNewRegisterAsync(admin, till.BranchId, "C2");
        await OpenAsync(other, otherRegisterId);
        var sale = await SaleOfAsync(other, product);

        Assert.Equal(HttpStatusCode.OK, (await TryParkAsync(other, sale, "otra caja")).StatusCode);
    }

    [Fact]
    public async Task Resume_FromTheSameRegisterByAnotherCashier_ReturnsDraftWithTheNewCashierAndKeepsParkedBy()
    {
        var (owner, other) = await SharedRegisterAsync();
        var product = await PlainProductAsync("Gaseosa", "3500.0000");
        var parked = await ParkedAsync(owner.Client, product, "Mesa 2", "2");

        var response = await TryResumeAsync(other.Client, parked);
        var resumed = await OkAsync(response);

        Assert.Equal("DRAFT", resumed["status"]!.GetValue<string>());
        Assert.Equal(other.User.Id, resumed["cashier_id"]!.GetValue<Guid>());
        Assert.Equal(owner.User.Id, resumed["parked_by"]!.GetValue<Guid>());
        Assert.Equal(7000m, Total(resumed));
        Assert.Equal(3500m, Dec(resumed["lines"]![0]!["unit_price"]));
        Assert.Equal($"\"{VersionOf(resumed)}\"", response.Headers.ETag!.Tag);
        Assert.Equal(other.User.Id, await ScalarAsync<Guid>("SELECT cashier_id FROM sales.sales WHERE id = @id", ("id", IdOf(parked))));
        Assert.Equal(owner.User.Id, await ScalarAsync<Guid>("SELECT parked_by FROM sales.sales WHERE id = @id", ("id", IdOf(parked))));

        var edited = await OkAsync(await TryAddLineAsync(other.Client, resumed, new { variant_id = product.VariantId, quantity = "1" }));
        Assert.Equal(10500m, Total(edited));
        var done = await CompleteAsync(other.Client, edited, CashPayment("10500.0000"));
        Assert.Equal("COMPLETED", done["status"]!.GetValue<string>());
        var empty = await GetOkAsync(owner.Client, $"/api/v1/sales?status=PARKED&register_id={owner.RegisterId}");
        Assert.Empty(empty["data"]!.AsArray());
    }

    [Fact]
    public async Task Resume_FromAnotherRegister_ReturnsSaleRegisterMismatch()
    {
        var till = await OpenTillAsync();
        var parked = await ParkedAsync(till.Client, await PlainProductAsync("Gaseosa", "3500.0000"));
        var admin = await CreateAdminClientAsync();
        var (elsewhere, _) = await CashierOnNewRegisterAsync(admin, till.BranchId, "C2");

        var response = await TryResumeAsync(elsewhere, parked);

        Assert.Equal("SALE_REGISTER_MISMATCH", await ProblemCodeAsync(response, HttpStatusCode.Conflict));
        Assert.Equal("PARKED", await SaleStatusAsync(parked));
    }

    [Fact]
    public async Task Resume_ADraftSale_ReturnsSaleNotEditable()
    {
        var till = await OpenTillAsync();
        var sale = await SaleOfAsync(till.Client, await PlainProductAsync("Gaseosa", "3500.0000"));

        var response = await TryResumeAsync(till.Client, sale);

        Assert.Equal("SALE_NOT_EDITABLE", await ProblemCodeAsync(response, HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Resume_WithStaleVersion_Returns412()
    {
        var till = await OpenTillAsync();
        var parked = await ParkedAsync(till.Client, await PlainProductAsync("Gaseosa", "3500.0000"));

        var response = await TryResumeAsync(till.Client, parked, VersionOf(parked) - 1);

        Assert.Equal("VERSION_MISMATCH", await ProblemCodeAsync(response, HttpStatusCode.PreconditionFailed));
    }

    [Fact]
    public async Task Resume_WhenTheCashSessionIsClosing_ReturnsCashSessionClosed()
    {
        var till = await OpenTillAsync();
        var parked = await ParkedAsync(till.Client, await PlainProductAsync("Gaseosa", "3500.0000"));
        Assert.Equal(HttpStatusCode.OK, (await StartClosingAsync(till.Client, till.SessionId)).StatusCode);

        var response = await TryResumeAsync(till.Client, parked);

        Assert.Equal("CASH_SESSION_CLOSED", await ProblemCodeAsync(response, HttpStatusCode.Conflict));
        Assert.Equal("PARKED", await SaleStatusAsync(parked));
    }

    [Fact]
    public async Task CloseSession_WithAParkedSale_ReturnsOpenSalesPending()
    {
        var till = await OpenTillAsync();
        var parked = await ParkedAsync(till.Client, await PlainProductAsync("Gaseosa", "3500.0000"));
        Assert.Equal(HttpStatusCode.OK, (await StartClosingAsync(till.Client, till.SessionId)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await DeclareAsync(till.Client, till.SessionId, "100000.0000", "50000.0000")).StatusCode);

        var blocked = await CloseAsync(till.Client, till.SessionId);

        Assert.Equal("OPEN_SALES_PENDING", await ProblemCodeAsync(blocked, HttpStatusCode.Conflict));
        Assert.Contains(IdOf(parked), (await SaleIdsBlockingAsync(till.SessionId)));
    }

    [Fact]
    public async Task CloseSession_AfterTheParkedSaleWasCompleted_Succeeds()
    {
        var till = await OpenTillAsync();
        var product = await PlainProductAsync("Gaseosa", "3500.0000");
        var parked = await ParkedAsync(till.Client, product);
        var resumed = await OkAsync(await TryResumeAsync(till.Client, parked));
        var done = await CompleteAsync(till.Client, resumed, CashPayment("3500.0000"));
        Assert.Equal("COMPLETED", done["status"]!.GetValue<string>());

        Assert.Equal(HttpStatusCode.OK, (await StartClosingAsync(till.Client, till.SessionId)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await DeclareAsync(till.Client, till.SessionId, "103500.0000", "50000.0000")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await CloseAsync(till.Client, till.SessionId)).StatusCode);
    }

    [Fact]
    public async Task Purge_ParkedSaleIdleOver24Hours_IsDiscardedAsExpired()
    {
        var till = await OpenTillAsync();
        var product = await PlainProductAsync("Gaseosa", "3500.0000");
        var stale = await ParkedAsync(till.Client, product, "Mesa vieja");
        Clock.Advance(TimeSpan.FromHours(20));
        var recent = await ParkedAsync(till.Client, product, "Mesa nueva");
        Clock.Advance(TimeSpan.FromHours(5));

        await RunPurgeAsync();

        Assert.Equal("DISCARDED", await SaleStatusAsync(stale));
        Assert.Equal("PARKED", await SaleStatusAsync(recent));
        Assert.Equal(1, await OutboxCountAsync("sale.discarded"));
        var payload = JsonNode.Parse((await ScalarAsync<string>("SELECT payload::text FROM platform.outbox WHERE type = 'sale.discarded'"))!)!;
        Assert.Equal("EXPIRED", payload["reason"]!.GetValue<string>());
        Assert.Equal(IdOf(stale), payload["sale_id"]!.GetValue<Guid>());

        var list = await GetOkAsync(till.Client, $"/api/v1/sales?status=PARKED&register_id={till.RegisterId}");
        Assert.Equal(IdOf(recent), Assert.Single(list["data"]!.AsArray())!["id"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task Purge_ParkedSaleWithRecentActivity_IsKept()
    {
        var till = await OpenTillAsync();
        var parked = await ParkedAsync(till.Client, await PlainProductAsync("Gaseosa", "3500.0000"));

        Clock.Advance(TimeSpan.FromHours(23));
        await RunPurgeAsync();

        Assert.Equal("PARKED", await SaleStatusAsync(parked));
    }

    [Fact]
    public async Task List_Parked_FiltersByRegisterShowsEveryCashiersAndSortsByTotal()
    {
        var (owner, other) = await SharedRegisterAsync();
        var product = await PlainProductAsync("Gaseosa", "3500.0000");
        var big = await ParkedAsync(owner.Client, product, "Grande", "4");
        var small = await ParkedAsync(other.Client, product, "Chica", "1");
        await SaleOfAsync(owner.Client, product);

        var byTotal = await GetOkAsync(other.Client, $"/api/v1/sales?status=PARKED&register_id={owner.RegisterId}&sort=total");
        var newest = await GetOkAsync(owner.Client, $"/api/v1/sales?status=PARKED&register_id={owner.RegisterId}");
        var nobody = await GetOkAsync(owner.Client, $"/api/v1/sales?status=PARKED&register_id={Guid.NewGuid()}");

        Assert.Equal(new[] { IdOf(small), IdOf(big) }, byTotal["data"]!.AsArray().Select(row => row!["id"]!.GetValue<Guid>()));
        Assert.Equal(new[] { IdOf(small), IdOf(big) }, newest["data"]!.AsArray().Select(row => row!["id"]!.GetValue<Guid>()));
        Assert.Empty(nobody["data"]!.AsArray());
        var general = await GetOkAsync(owner.Client, "/api/v1/sales");
        Assert.Empty(general["data"]!.AsArray());
    }

    [Fact]
    public async Task List_ParkedWithPaging_ContinuesWithTheCursor()
    {
        var till = await OpenTillAsync();
        var product = await PlainProductAsync("Gaseosa", "3500.0000");
        for (var i = 0; i < 3; i++)
        {
            await ParkedAsync(till.Client, product, $"Mesa {i}");
            Clock.Advance(TimeSpan.FromSeconds(1));
        }

        var first = await GetOkAsync(till.Client, $"/api/v1/sales?status=PARKED&register_id={till.RegisterId}&limit=2");
        var second = await GetOkAsync(till.Client, $"/api/v1/sales?status=PARKED&register_id={till.RegisterId}&limit=2&cursor={Uri.EscapeDataString(first["next_cursor"]!.GetValue<string>())}");

        Assert.Equal(2, first["data"]!.AsArray().Count);
        Assert.Equal("Mesa 2", first["data"]![0]!["parked_label"]!.GetValue<string>());
        Assert.Equal("Mesa 0", Assert.Single(second["data"]!.AsArray())!["parked_label"]!.GetValue<string>());
        Assert.Null(second["next_cursor"]);
    }

    // ----- helpers ------------------------------------------------------------------------------------------------------------

    private async Task<IReadOnlyList<Guid>> SaleIdsBlockingAsync(Guid sessionId) =>
        (await WithScopeAsync(sp => sp.GetRequiredService<ISalesSessionProbe>().GetBlockingSalesAsync(sessionId))).OpenSaleIds;

    /// <summary>A cashier signed in on a terminal paired to a new register of the branch (without an open cash session).</summary>
    private async Task<(HttpClient Client, Guid RegisterId)> CashierOnNewRegisterAsync(HttpClient admin, Guid branchId, string code)
    {
        var created = await OkAsync(await PostAsync(admin, "/api/v1/registers", new { branch_id = branchId, code, name = $"Caja {code}" }), HttpStatusCode.Created);
        var registerId = IdOf(created);
        var (_, deviceToken) = await PairTerminalAsync(admin, registerId);
        var user = await CreateUserAsync("cajero");
        var client = NewClient();
        client.DefaultRequestHeaders.Add("X-Device-Token", deviceToken);
        var login = await client.PostAsJsonAsync("/api/v1/auth/pin-login", new { username = user.Username, pin = user.Pin }, Json);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await ReadAsync(login))["access_token"]!.GetValue<string>());
        return (client, registerId);
    }
}
