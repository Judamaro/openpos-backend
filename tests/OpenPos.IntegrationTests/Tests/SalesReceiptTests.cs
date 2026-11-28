// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>TIC-01 (receipt, ESC/POS, print status, printers and templates) and TIC-03 (reprint and search).</summary>
[Collection(ApiCollection.Name)]
public sealed class SalesReceiptTests(OpenPosFixture fixture) : CheckoutTestBase(fixture)
{
    private async Task<Guid> PrinterAsync(HttpClient admin, int width = 80, string codepage = "CP858")
    {
        var created = await CreatedAsync(admin, "/api/v1/printers", new { name = "Termica " + width, connection_type = "USB", paper_width = width, codepage });
        return IdOf(created);
    }

    private async Task<(Till Till, JsonNode Sale)> CompletedAsync(string role = "cajero", string price = "6000.0000", params object[] payments)
    {
        var till = await OpenTillAsync(role);
        var product = await PlainProductAsync("Café molido", price);
        var sale = await CompleteAsync(till.Client, await SaleOfAsync(till.Client, product), payments.Length == 0 ? [CashPayment(price)] : payments);
        return (till, sale);
    }

    [Fact]
    public async Task GetReceipt_OfACompletedSale_ReturnsTheNeutralDocumentWithTaxesByRate()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var rate = await CreateTaxRateAsync(admin, "IVA", 19m);
        var profile = await CreateTaxProfileAsync(admin, "General", [IdOf(rate)], true);
        var product = await PlainProductAsync("Café molido", "11900.0000", IdOf(profile));
        var sale = await CompleteAsync(till.Client, await SaleOfAsync(till.Client, product, "2"), CashPayment("23800.0000", "30000.0000"));

        var receipt = await GetOkAsync(till.Client, $"/api/v1/sales/{IdOf(sale)}/receipt");

        Assert.Equal("A-00000001", receipt["ticket_number"]!.GetValue<string>());
        Assert.Equal("Tienda de Prueba SAS", receipt["business"]!["legal_name"]!.GetValue<string>());
        Assert.Equal("800197268-4", receipt["business"]!["tax_id"]!.GetValue<string>());
        Assert.Equal($"/r/{IdOf(sale)}", receipt["qr_content"]!.GetValue<string>());
        Assert.Null(receipt["customer"]);
        Assert.Equal("Caja 1", receipt["register_name"]!.GetValue<string>());
        Assert.False(string.IsNullOrWhiteSpace(receipt["cashier_name"]!.GetValue<string>()));
        Assert.Single(receipt["taxes"]!.AsArray());
        Assert.Equal("IVA", receipt["taxes"]![0]!["name"]!.GetValue<string>());
        Assert.Equal(3800m, Dec(receipt["tax_total"]));
        Assert.Equal(6200m, Dec(receipt["change_total"]));
        Assert.Equal("Café molido", receipt["lines"]![0]!["name"]!.GetValue<string>());
        Assert.True(receipt["opens_drawer"]!.GetValue<bool>());
        Assert.Equal("RECEIPT", await ScalarAsync<string>("SELECT type FROM sales.print_templates WHERE id = @id", ("id", receipt["template"]!["id"]!.GetValue<Guid>())));
    }

    [Fact]
    public async Task GetReceipt_WithACustomer_IncludesItUnlessItIsConsumidorFinal()
    {
        var till = await OpenTillAsync();
        var admin = await CreateAdminClientAsync();
        var ana = await CreatedAsync(admin, "/api/v1/customers", new { full_name = "Ana Perez", type = "PERSON" });
        var product = await PlainProductAsync("Pan", "1000.0000");
        var withCustomer = await NewSaleAsync(till.Client, extra: new { customer_id = IdOf(ana) });
        withCustomer = await AddAsync(till.Client, withCustomer, product);
        var done = await CompleteAsync(till.Client, withCustomer, CashPayment("1000.0000"));
        var plain = await CompleteAsync(till.Client, await SaleOfAsync(till.Client, product), CashPayment("1000.0000"));

        var first = await GetOkAsync(till.Client, $"/api/v1/sales/{IdOf(done)}/receipt");
        var second = await GetOkAsync(till.Client, $"/api/v1/sales/{IdOf(plain)}/receipt");

        Assert.Equal("Ana Perez", first["customer"]!["name"]!.GetValue<string>());
        Assert.Null(second["customer"]);
    }

    [Fact]
    public async Task GetReceipt_OfADraft_IsInvalidState()
    {
        var till = await OpenTillAsync();
        var sale = await SaleOfAsync(till.Client, await PlainProductAsync("Pan", "1000.0000"));

        var response = await GetAsync(till.Client, $"/api/v1/sales/{IdOf(sale)}/receipt");

        Assert.Equal("INVALID_STATE", await ProblemCodeAsync(response, HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task GetReceipt_AsEscPos_ReturnsBytesForThePrinterWithCutAndDrawer()
    {
        var (till, sale) = await CompletedAsync();
        var admin = await CreateAdminClientAsync();
        var printer = await PrinterAsync(admin, 58);

        var response = await GetAsync(till.Client, $"/api/v1/sales/{IdOf(sale)}/receipt?format=escpos&printer_id={printer}");
        var bytes = await response.Content.ReadAsByteArrayAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/octet-stream", response.Content.Headers.ContentType!.MediaType);
        Assert.Equal(new byte[] { 0x1B, 0x40, 0x1B, 0x74, 19 }, bytes[..5]);
        Assert.True(bytes.AsSpan().IndexOf(new byte[] { 0x1B, 0x70, 0x00, 0x19, 0xFA }) >= 0);
        Assert.Equal(new byte[] { 0x1D, 0x56, 0x42, 0x00 }, bytes[^4..]);
        Assert.Contains("A-00000001", System.Text.Encoding.Latin1.GetString(bytes));
    }

    [Fact]
    public async Task GetReceipt_OfACardSale_DoesNotOpenTheDrawer()
    {
        var (till, sale) = await CompletedAsync(payments: CardPayment("6000.0000"));

        var response = await GetAsync(till.Client, $"/api/v1/sales/{IdOf(sale)}/receipt?format=escpos");
        var bytes = await response.Content.ReadAsByteArrayAsync();

        Assert.True(bytes.AsSpan().IndexOf(new byte[] { 0x1B, 0x70, 0x00, 0x19, 0xFA }) < 0);
    }

    [Fact]
    public async Task GetReceipt_AsText_ReturnsThePlainLayout()
    {
        var (till, sale) = await CompletedAsync();

        var response = await GetAsync(till.Client, $"/api/v1/sales/{IdOf(sale)}/receipt?format=text");
        var text = await response.Content.ReadAsStringAsync();

        Assert.Contains("Tienda de Prueba SAS", text);
        Assert.Contains("TOTAL", text);
        Assert.All(text.Split('\n').Where(line => !line.StartsWith("[QR]", StringComparison.Ordinal)), line => Assert.True(line.Length <= 48));
    }

    [Fact]
    public async Task GetReceipt_WithUnknownPrinter_ReturnsPrinterNotFound()
    {
        var (till, sale) = await CompletedAsync();

        var response = await GetAsync(till.Client, $"/api/v1/sales/{IdOf(sale)}/receipt?format=escpos&printer_id={Guid.NewGuid()}");

        Assert.Equal("PRINTER_NOT_FOUND", await ProblemCodeAsync(response, HttpStatusCode.NotFound));
    }

    [Fact]
    public async Task PrintStatus_WithPrintedOrFailed_RecordsItWithoutChangingTheSale()
    {
        var (till, sale) = await CompletedAsync();

        var failed = await OkAsync(await PostAsync(till.Client, $"/api/v1/sales/{IdOf(sale)}/print-status", new { status = "FAILED", error = "sin papel" }));
        var printed = await OkAsync(await PostAsync(till.Client, $"/api/v1/sales/{IdOf(sale)}/print-status", new { status = "PRINTED" }));

        Assert.Equal("FAILED", failed["print_status"]!.GetValue<string>());
        Assert.Equal("PRINTED", printed["print_status"]!.GetValue<string>());
        Assert.Equal("COMPLETED", printed["status"]!.GetValue<string>());
        Assert.Equal("COMPLETED", await SaleStatusAsync(sale));
        Assert.Equal(1, await OutboxCountAsync("receipt.print_failed"));
        Assert.Equal(1, await OutboxCountAsync("receipt.printed"));
        Assert.Equal(400, (int)(await PostAsync(till.Client, $"/api/v1/sales/{IdOf(sale)}/print-status", new { status = "DONE" })).StatusCode);
    }

    // ----- reprint -------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Reprint_OfTheLastSaleByTheCashier_IsFreeCountedAndAudited()
    {
        var (till, sale) = await CompletedAsync();

        var copy = await OkAsync(await PostAsync(till.Client, $"/api/v1/sales/{IdOf(sale)}/reprint"));
        var second = await OkAsync(await PostAsync(till.Client, $"/api/v1/sales/{IdOf(sale)}/reprint"));

        Assert.True(copy["is_copy"]!.GetValue<bool>());
        Assert.Equal(1, copy["reprint_number"]!.GetValue<int>());
        Assert.Equal(2, second["reprint_number"]!.GetValue<int>());
        Assert.NotNull(copy["reprinted_at"]);
        Assert.Equal(2, await ScalarAsync<int>("SELECT reprint_count FROM sales.sales WHERE id = @id", ("id", IdOf(sale))));
        Assert.Equal(2, await AuditCountAsync("sale.receipt.reprinted"));
        Assert.Equal(2, await OutboxCountAsync("receipt.reprinted"));
    }

    [Fact]
    public async Task Reprint_OfAnOlderSale_NeedsThePermission()
    {
        var till = await OpenTillAsync();
        var supervisor = await CreateSupervisorClientAsync();
        var product = await PlainProductAsync("Pan", "1000.0000");
        var older = await CompleteAsync(till.Client, await SaleOfAsync(till.Client, product), CashPayment("1000.0000"));
        await CompleteAsync(till.Client, await SaleOfAsync(till.Client, product), CashPayment("1000.0000"));

        var forbidden = await PostAsync(till.Client, $"/api/v1/sales/{IdOf(older)}/reprint");
        var allowed = await PostAsync(supervisor.Client, $"/api/v1/sales/{IdOf(older)}/reprint");

        Assert.Equal("FORBIDDEN", await ProblemCodeAsync(forbidden, HttpStatusCode.Forbidden));
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
    }

    [Fact]
    public async Task Reprint_EqualsTheOriginalExceptTheCopyFields()
    {
        var (till, sale) = await CompletedAsync();
        var original = await GetOkAsync(till.Client, $"/api/v1/sales/{IdOf(sale)}/receipt");

        var copy = await OkAsync(await PostAsync(till.Client, $"/api/v1/sales/{IdOf(sale)}/reprint"));

        foreach (var field in new[] { "is_copy", "reprint_number", "reprinted_at" })
        {
            original.AsObject().Remove(field);
            copy.AsObject().Remove(field);
        }

        Assert.Equal(original.ToJsonString(), copy.ToJsonString());
    }

    [Fact]
    public async Task Reprint_AfterAChangeOfTheCatalog_UsesTheStoredSnapshots()
    {
        var (till, sale) = await CompletedAsync();
        await ExecuteSqlAsync("UPDATE catalog.products SET name = 'Renombrado'");
        await ExecuteSqlAsync("UPDATE organization.business_settings SET legal_name = legal_name");

        var copy = await OkAsync(await PostAsync(till.Client, $"/api/v1/sales/{IdOf(sale)}/reprint"));

        Assert.Equal("Café molido", copy["lines"]![0]!["name"]!.GetValue<string>());
    }

    [Fact]
    public async Task Reprint_OfAVoidedSale_CarriesTheAnuladaLegendAndTheOtherwiseSameDocument()
    {
        var till = await OpenTillAsync("supervisor");
        var product = await PlainProductAsync("Pan", "6000.0000");
        var sale = await CompleteAsync(till.Client, await SaleOfAsync(till.Client, product), CashPayment("6000.0000"));
        var original = await GetOkAsync(till.Client, $"/api/v1/sales/{IdOf(sale)}/receipt");
        await OkAsync(await TryVoidAsync(till.Client, sale));

        var copy = await OkAsync(await PostAsync(till.Client, $"/api/v1/sales/{IdOf(sale)}/reprint"));
        var text = await (await PostAsync(till.Client, $"/api/v1/sales/{IdOf(sale)}/reprint?format=text")).Content.ReadAsStringAsync();

        Assert.True(copy["is_voided"]!.GetValue<bool>());
        Assert.Equal("ANULADA", copy["void_legend"]!.GetValue<string>());
        Assert.Contains("ANULADA", text);
        Assert.Contains("COPIA", text);
        foreach (var field in new[] { "is_copy", "reprint_number", "reprinted_at", "is_voided", "void_legend", "status" })
        {
            original.AsObject().Remove(field);
            copy.AsObject().Remove(field);
        }

        Assert.Equal(original.ToJsonString(), copy.ToJsonString());
    }

    // ----- printers and templates ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Printers_Crud_WorksWithVersionsAndValidation()
    {
        var admin = await CreateAdminClientAsync();
        var created = await CreatedAsync(admin, "/api/v1/printers", new { name = "Mostrador", connection_type = "network", address = "192.168.1.50:9100", paper_width = 80 });
        var id = IdOf(created);

        var patched = await OkAsync(await PatchAsync(admin, $"/api/v1/printers/{id}", new { paper_width = 58, codepage = "cp437" }, ETagOf(await admin.GetAsync($"/api/v1/printers/{id}"))));
        var listed = await GetOkAsync(admin, "/api/v1/printers");
        var invalid = await admin.PostAsJsonAsync("/api/v1/printers", new { name = "X", connection_type = "USB", paper_width = 70 }, Json);
        var deleted = await admin.DeleteAsync($"/api/v1/printers/{id}");

        Assert.Equal("CP858", created["codepage"]!.GetValue<string>());
        Assert.Equal(32, patched["columns"]!.GetValue<int>());
        Assert.Equal("CP437", patched["codepage"]!.GetValue<string>());
        Assert.Single(listed["data"]!.AsArray());
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
    }

    [Fact]
    public async Task Printers_ByACashier_CanBeReadButNotManaged()
    {
        var till = await OpenTillAsync();

        var read = await till.Client.GetAsync("/api/v1/printers");
        var create = await till.Client.PostAsJsonAsync("/api/v1/printers", new { name = "X", connection_type = "USB", paper_width = 80 }, Json);

        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
    }

    [Fact]
    public async Task Templates_WithBrokenSyntax_ReturnTemplateInvalidWithLineAndColumn()
    {
        var admin = await CreateAdminClientAsync();

        var response = await admin.PostAsJsonAsync("/api/v1/print-templates", new { type = "RECEIPT", name = "Rota", body = "uno\ndos {{#lines}}\n{{name}}", paper_width = 80 }, Json);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var body = await ReadAsync(response);
        Assert.Equal("TEMPLATE_INVALID", body["code"]!.GetValue<string>());
        Assert.Equal(2, body["line"]!.GetValue<int>());
        Assert.Equal(5, body["column"]!.GetValue<int>());
    }

    [Fact]
    public async Task Templates_SeededDefaults_CoverEveryTypeAndWidth()
    {
        var admin = await CreateAdminClientAsync();

        var list = await GetOkAsync(admin, "/api/v1/print-templates");

        var pairs = list["data"]!.AsArray().Select(item => $"{item!["type"]!.GetValue<string>()}-{item["paper_width"]!.GetValue<int>()}").Order().ToArray();
        Assert.Equal(new[] { "CASH_MOVEMENT-58", "CASH_MOVEMENT-80", "RECEIPT-58", "RECEIPT-80", "Z_REPORT-58", "Z_REPORT-80" }, pairs);
    }

    [Fact]
    public async Task Templates_ANewDefault_ReplacesTheOldOneAndIsUsedByTheReceipt()
    {
        var (till, sale) = await CompletedAsync();
        var admin = await CreateAdminClientAsync();
        var created = await CreatedAsync(admin, "/api/v1/print-templates", new { type = "RECEIPT", name = "Corto", body = "{{#bold}}{{ticket_number}}{{/bold}}\n{{cut}}", paper_width = 80, is_default = true });

        var receipt = await GetOkAsync(till.Client, $"/api/v1/sales/{IdOf(sale)}/receipt");
        var text = await (await GetAsync(till.Client, $"/api/v1/sales/{IdOf(sale)}/receipt?format=text")).Content.ReadAsStringAsync();

        Assert.Equal(IdOf(created), receipt["template"]!["id"]!.GetValue<Guid>());
        Assert.StartsWith("A-00000001", text);
        Assert.Equal(1, await CountAsync("sales.print_templates", "type = 'RECEIPT' AND paper_width = 80 AND is_default AND register_id IS NULL"));
    }

    [Fact]
    public async Task Templates_Preview_RendersASampleSaleWithAccents()
    {
        var admin = await CreateAdminClientAsync();
        var templateId = await ScalarAsync<Guid>("SELECT id FROM sales.print_templates WHERE type = 'RECEIPT' AND paper_width = 58");

        var preview = await OkAsync(await PostAsync(admin, $"/api/v1/print-templates/{templateId}/preview", new { }));

        Assert.Equal(32, preview["columns"]!.GetValue<int>());
        Assert.Contains("José Núñez", preview["text"]!.GetValue<string>());
        Assert.Contains((byte)0xA4, Convert.FromBase64String(preview["escpos_base64"]!.GetValue<string>()));
    }

    [Fact]
    public async Task Templates_ByACashier_CannotBeManaged()
    {
        var till = await OpenTillAsync();

        var response = await till.Client.PostAsJsonAsync("/api/v1/print-templates", new { type = "RECEIPT", name = "X", body = "x", paper_width = 80 }, Json);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    // ----- search --------------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Search_ByTicketTotalReferenceCustomerAndStatus_FindsTheSale()
    {
        var till = await OpenTillAsync("supervisor");
        var admin = await CreateAdminClientAsync();
        var ana = await CreatedAsync(admin, "/api/v1/customers", new { full_name = "Ana Perez", type = "PERSON" });
        var product = await PlainProductAsync("Pan", "6000.0000");
        var cheap = await PlainProductAsync("Chicle", "500.0000");
        var withCard = await AddAsync(till.Client, await NewSaleAsync(till.Client, extra: new { customer_id = IdOf(ana) }), product);
        var first = await CompleteAsync(till.Client, withCard, CardPayment("6000.0000", "AB-9876"));
        var second = await CompleteAsync(till.Client, await SaleOfAsync(till.Client, cheap), CashPayment("500.0000"));
        await OkAsync(await TryVoidAsync(till.Client, second));

        async Task<string[]> FindAsync(string query) =>
            (await GetOkAsync(till.Client, "/api/v1/sales?" + query))["data"]!.AsArray().Select(item => item!["ticket_number"]!.GetValue<string>()).ToArray();

        Assert.Equal(["A-00000001"], await FindAsync("ticket_number=a-00000001"));
        Assert.Equal(["A-00000001"], await FindAsync("total=6000"));
        Assert.Equal(["A-00000001"], await FindAsync("reference_last4=9876"));
        Assert.Equal(["A-00000001"], await FindAsync($"customer_id={IdOf(ana)}"));
        Assert.Equal(["A-00000002"], await FindAsync("status=VOIDED"));
        Assert.Equal(["A-00000002", "A-00000001"], await FindAsync("from=2020-01-01T00:00:00Z&to=2100-01-01T00:00:00Z"));
        Assert.Empty(await FindAsync("from=2100-01-01T00:00:00Z"));
        Assert.Equal(IdOf(first), (await GetOkAsync(till.Client, "/api/v1/sales?reference_last4=9876"))["data"]![0]!["id"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task Search_WithCursor_PagesNewestFirstWithoutRepeats()
    {
        var till = await OpenTillAsync("supervisor");
        var product = await PlainProductAsync("Pan", "1000.0000");
        for (var i = 0; i < 5; i++)
        {
            await CompleteAsync(till.Client, await SaleOfAsync(till.Client, product), CashPayment("1000.0000"));
        }

        var seen = new List<string>();
        string? cursor = null;
        do
        {
            var page = await GetOkAsync(till.Client, "/api/v1/sales?limit=2" + (cursor is null ? string.Empty : "&cursor=" + cursor));
            seen.AddRange(page["data"]!.AsArray().Select(item => item!["ticket_number"]!.GetValue<string>()));
            cursor = page["next_cursor"]?.GetValue<string>();
        }
        while (cursor is not null);

        Assert.Equal(["A-00000005", "A-00000004", "A-00000003", "A-00000002", "A-00000001"], seen);
        Assert.Equal(HttpStatusCode.BadRequest, (await GetAsync(till.Client, "/api/v1/sales?cursor=garbage")).StatusCode);
    }

    [Fact]
    public async Task Search_IsScopedToTheBranchOfTheCaller()
    {
        var till = await OpenTillAsync("supervisor");
        var product = await PlainProductAsync("Pan", "1000.0000");
        await CompleteAsync(till.Client, await SaleOfAsync(till.Client, product), CashPayment("1000.0000"));
        await ExecuteSqlAsync("UPDATE sales.sales SET branch_id = gen_random_uuid()");

        var page = await GetOkAsync(till.Client, "/api/v1/sales");

        Assert.Empty(page["data"]!.AsArray());
    }

    [Fact]
    public async Task Search_ByACashier_OnlyFindsTheirOwnSales()
    {
        var till = await OpenTillAsync();
        var product = await PlainProductAsync("Pan", "1000.0000");
        await CompleteAsync(till.Client, await SaleOfAsync(till.Client, product), CashPayment("1000.0000"));
        await ExecuteSqlAsync("UPDATE sales.sales SET cashier_id = gen_random_uuid()");

        var page = await GetOkAsync(till.Client, "/api/v1/sales");

        Assert.Empty(page["data"]!.AsArray());
    }
}
