// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CFG-01: business settings (If-Match, currency lock, events, audit) and the logo.</summary>
public sealed class BusinessSettingsTests(OpenPosFixture fixture) : ApiTestBase(fixture)
{
    private static async Task<JsonNode> ReadAsync(HttpResponseMessage response) => JsonNode.Parse(await response.Content.ReadAsStringAsync())!;

    private static HttpRequestMessage Patch(object body, string? ifMatch)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, "/api/v1/settings/business") { Content = JsonContent.Create(body, options: Json) };
        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return request;
    }

    [Fact]
    public async Task Get_returns_the_settings_with_the_version_as_ETag()
    {
        var admin = await CreateAdminClientAsync();

        var response = await admin.GetAsync("/api/v1/settings/business");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("\"1\"", response.Headers.ETag!.Tag);
        var body = await ReadAsync(response);
        Assert.Equal("Tienda de Prueba SAS", body["legal_name"]!.GetValue<string>());
        Assert.Equal("COP", body["base_currency"]!.GetValue<string>());
        Assert.Equal("es-CO", body["locale"]!.GetValue<string>());
        Assert.True(body["prices_include_tax"]!.GetValue<bool>());
        Assert.Equal("HALF_UP", body["rounding_mode"]!.GetValue<string>());
        Assert.True(body["require_discount_reason"]!.GetValue<bool>());
        Assert.False(body["currency_locked"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Patch_needs_If_Match_and_rejects_a_stale_version()
    {
        var admin = await CreateAdminClientAsync();

        var missing = await admin.SendAsync(Patch(new { trade_name = "Nuevo" }, ifMatch: null));
        Assert.Equal((HttpStatusCode)428, missing.StatusCode);
        Assert.Equal("PRECONDITION_REQUIRED", (await ReadAsync(missing))["code"]!.GetValue<string>());

        var stale = await admin.SendAsync(Patch(new { trade_name = "Nuevo" }, "\"7\""));
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        Assert.Equal("VERSION_MISMATCH", (await ReadAsync(stale))["code"]!.GetValue<string>());

        Assert.Equal("La Tienda", (await ScalarAsync<string>("SELECT coalesce(trade_name, '') FROM organization.business_settings")));
    }

    [Fact]
    public async Task Patch_updates_the_fields_publishes_the_event_with_old_and_new_values_and_audits_the_diff()
    {
        var admin = await CreateAdminClientAsync();

        var response = await admin.SendAsync(Patch(new { trade_name = "Mi Tienda", prices_include_tax = false, rounding_mode = "HALF_EVEN", cash_rounding_increment = "50" }, "\"1\""));

        Assert.True(HttpStatusCode.OK == response.StatusCode, await response.Content.ReadAsStringAsync());
        Assert.Equal("\"2\"", response.Headers.ETag!.Tag);
        var body = await ReadAsync(response);
        Assert.Equal("Mi Tienda", body["trade_name"]!.GetValue<string>());
        Assert.False(body["prices_include_tax"]!.GetValue<bool>());
        Assert.Equal("HALF_EVEN", body["rounding_mode"]!.GetValue<string>());
        Assert.Equal("50.0000", body["cash_rounding_increment"]!.GetValue<string>());

        var payload = JsonNode.Parse((await ScalarAsync<string>("SELECT payload::text FROM platform.outbox WHERE type = 'settings.business_updated'"))!)!;
        var changes = payload["changes"]!.AsArray();
        var trade = changes.Single(node => node!["field"]!.GetValue<string>() == "trade_name")!;
        Assert.Equal("La Tienda", trade["old"]!.GetValue<string>());
        Assert.Equal("Mi Tienda", trade["new"]!.GetValue<string>());
        Assert.Equal(4, changes.Count);

        var audit = (await ScalarAsync<string>("SELECT before::text || after::text FROM platform.audit_log WHERE action = 'settings.business.updated'"))!;
        Assert.Contains("La Tienda", audit);
        Assert.Contains("Mi Tienda", audit);
    }

    [Fact]
    public async Task A_PATCH_with_an_invalid_tax_id_is_422_and_changes_nothing()
    {
        var admin = await CreateAdminClientAsync();

        var response = await admin.SendAsync(Patch(new { tax_id = "900123456-7" }, "\"1\""));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("INVALID_TAX_ID", (await ReadAsync(response))["code"]!.GetValue<string>());
        Assert.Equal("800197268-4", (await ScalarAsync<string>("SELECT tax_id FROM organization.business_settings")));
    }

    [Fact]
    public async Task The_currency_is_locked_once_the_first_sale_locks_it()
    {
        var admin = await CreateAdminClientAsync();

        // Changing the currency is fine before the first sale (a PATCH to the same value is always fine).
        Assert.Equal(HttpStatusCode.OK, (await admin.SendAsync(Patch(new { base_currency = "USD" }, "\"1\""))).StatusCode);

        // Sales calls the lock inside its transaction.
        await WithScopeAsync(async sp =>
        {
            await using var tx = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            await sp.GetRequiredService<ICurrencyLock>().LockOnFirstSaleAsync();
            await tx.CommitAsync();
        });

        var locked = await admin.SendAsync(Patch(new { base_currency = "COP" }, "\"2\""));
        Assert.Equal(HttpStatusCode.Conflict, locked.StatusCode);
        Assert.Equal("CURRENCY_LOCKED", (await ReadAsync(locked))["code"]!.GetValue<string>());
        Assert.Equal("USD", (await ScalarAsync<string>("SELECT base_currency FROM organization.business_settings")));

        // Other fields stay editable, and re-sending the same currency is not a change.
        Assert.Equal(HttpStatusCode.OK, (await admin.SendAsync(Patch(new { base_currency = "USD", trade_name = "Otra" }, "\"2\""))).StatusCode);
        Assert.True((await ReadAsync(await admin.GetAsync("/api/v1/settings/business")))["currency_locked"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Locking_the_currency_in_a_rolled_back_transaction_does_not_lock_it()
    {
        await CompleteSetupAsync();

        await WithScopeAsync(async sp =>
        {
            await using var tx = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            await sp.GetRequiredService<ICurrencyLock>().LockOnFirstSaleAsync();
            await tx.RollbackAsync();
        });

        Assert.Null((await ScalarAsync<DateTime?>("SELECT currency_locked_at FROM organization.business_settings")));
    }

    [Fact]
    public async Task The_settings_reader_contract_exposes_what_later_phases_need()
    {
        await CompleteSetupAsync();

        var snapshot = await WithScopeAsync(sp => sp.GetRequiredService<IBusinessSettingsReader>().GetAsync());

        Assert.NotNull(snapshot);
        Assert.Equal("COP", snapshot.BaseCurrency);
        Assert.Equal(0, snapshot.CurrencyMinorUnits);
        Assert.True(snapshot.PricesIncludeTax);
        Assert.Equal("America/Bogota", snapshot.Timezone);
        Assert.Equal("800197268-4", snapshot.TaxId);
        Assert.Equal(OpenPos.SharedKernel.ValueObjects.RoundingMode.HalfUp, snapshot.RoundingMode);
    }

    [Fact]
    public async Task Settings_endpoints_require_their_permissions()
    {
        await CompleteSetupAsync();
        var cashier = await CreateCashierClientAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.Client.GetAsync("/api/v1/settings/business")).StatusCode);

        // A supervisor can read the settings (Annex A) but not update them.
        var (supervisor, _) = await CreateSupervisorClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await supervisor.GetAsync("/api/v1/settings/business")).StatusCode);
        var denied = await supervisor.SendAsync(Patch(new { trade_name = "x" }, "\"1\""));
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal("settings.business.update", (await ReadAsync(denied))["detail"]!.GetValue<string>());
    }

    // ----- logo ---------------------------------------------------------------------------------------------------------

    private static byte[] CreatePng(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.White);
        using var paint = new SKPaint { Color = new SKColor(200, 30, 30) };
        canvas.DrawCircle(width / 2f, height / 2f, Math.Min(width, height) / 3f, paint);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static byte[] CreateJpeg(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(new SKColor(250, 250, 250));
        using var paint = new SKPaint { Color = SKColors.Black };
        canvas.DrawRect(10, 10, width / 2f, height / 2f, paint);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 90);
        return data.ToArray();
    }

    private static HttpRequestMessage Logo(byte[] content, string contentType, string fileName)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(file, "file", fileName);
        return new HttpRequestMessage(HttpMethod.Put, "/api/v1/settings/business/logo") { Content = form };
    }

    [Fact]
    public async Task A_PNG_logo_is_stored_with_a_384px_monochrome_version()
    {
        var admin = await CreateAdminClientAsync();
        var png = CreatePng(800, 400);

        var response = await admin.SendAsync(Logo(png, "image/png", "logo.png"));

        Assert.True(HttpStatusCode.OK == response.StatusCode, await response.Content.ReadAsStringAsync());
        var body = await ReadAsync(response);
        Assert.Equal("image/png", body["content_type"]!.GetValue<string>());
        Assert.Equal(384, body["monochrome_width"]!.GetValue<int>());
        var originalId = body["logo_asset_id"]!.GetValue<Guid>();
        var monoId = body["logo_mono_asset_id"]!.GetValue<Guid>();

        await WithScopeAsync(async sp =>
        {
            var store = sp.GetRequiredService<IAssetStore>();
            await using var original = await store.OpenAsync(originalId);
            Assert.Equal("image/png", original!.Info.ContentType);
            Assert.Equal(png.Length, original.Info.Size);

            await using var mono = await store.OpenAsync(monoId);
            using var bitmap = SKBitmap.Decode(mono!.Content);
            Assert.Equal(384, bitmap.Width);
            Assert.Equal(192, bitmap.Height); // aspect ratio kept
            var colors = new HashSet<uint>();
            for (var y = 0; y < bitmap.Height; y += 4)
            {
                for (var x = 0; x < bitmap.Width; x += 4)
                {
                    colors.Add((uint)bitmap.GetPixel(x, y));
                }
            }

            Assert.Equal(2, colors.Count); // only black and white
        });

        Assert.Equal(originalId, (await ScalarAsync<Guid>("SELECT logo_asset_id FROM organization.business_settings")));
        Assert.Equal(2, (await ScalarAsync<long>("SELECT count(*) FROM platform.assets")));

        // Replacing the logo deletes the previous assets.
        var replaced = await admin.SendAsync(Logo(CreateJpeg(500, 500), "image/jpeg", "logo.jpg"));
        Assert.Equal(HttpStatusCode.OK, replaced.StatusCode);
        Assert.Equal("image/jpeg", (await ReadAsync(replaced))["content_type"]!.GetValue<string>());
        Assert.Equal(2, (await ScalarAsync<long>("SELECT count(*) FROM platform.assets")));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM platform.assets WHERE id = @id", ("id", originalId))));
    }

    [Fact]
    public async Task An_SVG_logo_is_stored_as_is_without_a_monochrome_raster()
    {
        var admin = await CreateAdminClientAsync();
        var svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"100\" height=\"50\"><rect width=\"100\" height=\"50\"/></svg>"u8.ToArray();

        var response = await admin.SendAsync(Logo(svg, "image/svg+xml", "logo.svg"));

        Assert.True(HttpStatusCode.OK == response.StatusCode, await response.Content.ReadAsStringAsync());
        var body = await ReadAsync(response);
        Assert.Equal("image/svg+xml", body["content_type"]!.GetValue<string>());
        Assert.Null(body["logo_mono_asset_id"]);
    }

    [Fact]
    public async Task Logos_over_1MB_are_422_LOGO_TOO_LARGE()
    {
        var admin = await CreateAdminClientAsync();
        var big = new byte[1024 * 1024 + 10];
        CreatePng(10, 10).CopyTo(big, 0);

        var response = await admin.SendAsync(Logo(big, "image/png", "big.png"));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("LOGO_TOO_LARGE", (await ReadAsync(response))["code"]!.GetValue<string>());
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM platform.assets")));
    }

    [Theory]
    [InlineData("image/gif")]
    [InlineData("application/pdf")]
    public async Task Other_types_are_422_LOGO_INVALID_TYPE_even_when_the_declared_type_lies(string declared)
    {
        var admin = await CreateAdminClientAsync();
        var gif = "GIF89a\x01\0\x01\0\0\0\0;"u8.ToArray();

        var response = await admin.SendAsync(Logo(gif, declared == "image/gif" ? "image/gif" : "image/png", "logo.png"));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("LOGO_INVALID_TYPE", (await ReadAsync(response))["code"]!.GetValue<string>());
    }

    [Fact]
    public async Task A_corrupt_png_and_an_svg_with_scripts_are_rejected()
    {
        var admin = await CreateAdminClientAsync();
        var corrupt = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4, 5 };
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await admin.SendAsync(Logo(corrupt, "image/png", "a.png"))).StatusCode);

        var evil = "<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>"u8.ToArray();
        var response = await admin.SendAsync(Logo(evil, "image/svg+xml", "a.svg"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("LOGO_INVALID_TYPE", (await ReadAsync(response))["code"]!.GetValue<string>());
    }
}
