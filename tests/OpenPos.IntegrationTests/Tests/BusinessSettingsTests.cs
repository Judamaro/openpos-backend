// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.IntegrationTests.Infrastructure;
using OpenPos.Modules.Organization.Contracts;
using OpenPos.Modules.Platform.Contracts;
using SkiaSharp;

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

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.ETag!.Tag.ShouldBe("\"1\"");
        var body = await ReadAsync(response);
        body["legal_name"]!.GetValue<string>().ShouldBe("Tienda de Prueba SAS");
        body["base_currency"]!.GetValue<string>().ShouldBe("COP");
        body["locale"]!.GetValue<string>().ShouldBe("es-CO");
        body["prices_include_tax"]!.GetValue<bool>().ShouldBeTrue();
        body["rounding_mode"]!.GetValue<string>().ShouldBe("HALF_UP");
        body["require_discount_reason"]!.GetValue<bool>().ShouldBeTrue();
        body["currency_locked"]!.GetValue<bool>().ShouldBeFalse();
    }

    [Fact]
    public async Task Patch_needs_If_Match_and_rejects_a_stale_version()
    {
        var admin = await CreateAdminClientAsync();

        var missing = await admin.SendAsync(Patch(new { trade_name = "Nuevo" }, ifMatch: null));
        missing.StatusCode.ShouldBe((HttpStatusCode)428);
        (await ReadAsync(missing))["code"]!.GetValue<string>().ShouldBe("PRECONDITION_REQUIRED");

        var stale = await admin.SendAsync(Patch(new { trade_name = "Nuevo" }, "\"7\""));
        stale.StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);
        (await ReadAsync(stale))["code"]!.GetValue<string>().ShouldBe("VERSION_MISMATCH");

        (await ScalarAsync<string>("SELECT coalesce(trade_name, '') FROM organization.business_settings")).ShouldBe("La Tienda");
    }

    [Fact]
    public async Task Patch_updates_the_fields_publishes_the_event_with_old_and_new_values_and_audits_the_diff()
    {
        var admin = await CreateAdminClientAsync();

        var response = await admin.SendAsync(Patch(new { trade_name = "Mi Tienda", prices_include_tax = false, rounding_mode = "HALF_EVEN", cash_rounding_increment = "50" }, "\"1\""));

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        response.Headers.ETag!.Tag.ShouldBe("\"2\"");
        var body = await ReadAsync(response);
        body["trade_name"]!.GetValue<string>().ShouldBe("Mi Tienda");
        body["prices_include_tax"]!.GetValue<bool>().ShouldBeFalse();
        body["rounding_mode"]!.GetValue<string>().ShouldBe("HALF_EVEN");
        body["cash_rounding_increment"]!.GetValue<string>().ShouldBe("50.0000");

        var payload = JsonNode.Parse((await ScalarAsync<string>("SELECT payload::text FROM platform.outbox WHERE type = 'settings.business_updated'"))!)!;
        var changes = payload["changes"]!.AsArray();
        var trade = changes.Single(c => c!["field"]!.GetValue<string>() == "trade_name")!;
        trade["old"]!.GetValue<string>().ShouldBe("La Tienda");
        trade["new"]!.GetValue<string>().ShouldBe("Mi Tienda");
        changes.Count.ShouldBe(4);

        var audit = (await ScalarAsync<string>("SELECT before::text || after::text FROM platform.audit_log WHERE action = 'settings.business.updated'"))!;
        audit.ShouldContain("La Tienda");
        audit.ShouldContain("Mi Tienda");
    }

    [Fact]
    public async Task A_PATCH_with_an_invalid_tax_id_is_422_and_changes_nothing()
    {
        var admin = await CreateAdminClientAsync();

        var response = await admin.SendAsync(Patch(new { tax_id = "900123456-7" }, "\"1\""));

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await ReadAsync(response))["code"]!.GetValue<string>().ShouldBe("INVALID_TAX_ID");
        (await ScalarAsync<string>("SELECT tax_id FROM organization.business_settings")).ShouldBe("800197268-4");
    }

    [Fact]
    public async Task The_currency_is_locked_once_the_first_sale_locks_it()
    {
        var admin = await CreateAdminClientAsync();

        // Changing the currency is fine before the first sale (a PATCH to the same value is always fine).
        (await admin.SendAsync(Patch(new { base_currency = "USD" }, "\"1\""))).StatusCode.ShouldBe(HttpStatusCode.OK);

        // Sales calls the lock inside its transaction.
        await WithScopeAsync(async sp =>
        {
            await using var tx = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            await sp.GetRequiredService<ICurrencyLock>().LockOnFirstSaleAsync();
            await tx.CommitAsync();
        });

        var locked = await admin.SendAsync(Patch(new { base_currency = "COP" }, "\"2\""));
        locked.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadAsync(locked))["code"]!.GetValue<string>().ShouldBe("CURRENCY_LOCKED");
        (await ScalarAsync<string>("SELECT base_currency FROM organization.business_settings")).ShouldBe("USD");

        // Other fields stay editable, and re-sending the same currency is not a change.
        (await admin.SendAsync(Patch(new { base_currency = "USD", trade_name = "Otra" }, "\"2\""))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadAsync(await admin.GetAsync("/api/v1/settings/business")))["currency_locked"]!.GetValue<bool>().ShouldBeTrue();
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

        (await ScalarAsync<DateTime?>("SELECT currency_locked_at FROM organization.business_settings")).ShouldBeNull();
    }

    [Fact]
    public async Task The_settings_reader_contract_exposes_what_later_phases_need()
    {
        await CompleteSetupAsync();

        var snapshot = await WithScopeAsync(sp => sp.GetRequiredService<IBusinessSettingsReader>().GetAsync());

        snapshot.ShouldNotBeNull();
        snapshot.BaseCurrency.ShouldBe("COP");
        snapshot.CurrencyMinorUnits.ShouldBe(0);
        snapshot.PricesIncludeTax.ShouldBeTrue();
        snapshot.Timezone.ShouldBe("America/Bogota");
        snapshot.TaxId.ShouldBe("800197268-4");
        snapshot.RoundingMode.ShouldBe(OpenPos.SharedKernel.ValueObjects.RoundingMode.HalfUp);
    }

    [Fact]
    public async Task Settings_endpoints_require_their_permissions()
    {
        await CompleteSetupAsync();
        var cashier = await CreateCashierClientAsync();

        (await cashier.Client.GetAsync("/api/v1/settings/business")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // A supervisor can read the settings (Annex A) but not update them.
        var (supervisor, _) = await CreateSupervisorClientAsync();
        (await supervisor.GetAsync("/api/v1/settings/business")).StatusCode.ShouldBe(HttpStatusCode.OK);
        var denied = await supervisor.SendAsync(Patch(new { trade_name = "x" }, "\"1\""));
        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ReadAsync(denied))["detail"]!.GetValue<string>().ShouldBe("settings.business.update");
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

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var body = await ReadAsync(response);
        body["content_type"]!.GetValue<string>().ShouldBe("image/png");
        body["monochrome_width"]!.GetValue<int>().ShouldBe(384);
        var originalId = body["logo_asset_id"]!.GetValue<Guid>();
        var monoId = body["logo_mono_asset_id"]!.GetValue<Guid>();

        await WithScopeAsync(async sp =>
        {
            var store = sp.GetRequiredService<IAssetStore>();
            await using var original = await store.OpenAsync(originalId);
            original!.Info.ContentType.ShouldBe("image/png");
            original.Info.Size.ShouldBe(png.Length);

            await using var mono = await store.OpenAsync(monoId);
            using var bitmap = SKBitmap.Decode(mono!.Content);
            bitmap.Width.ShouldBe(384);
            bitmap.Height.ShouldBe(192); // aspect ratio kept
            var colors = new HashSet<uint>();
            for (var y = 0; y < bitmap.Height; y += 4)
            {
                for (var x = 0; x < bitmap.Width; x += 4)
                {
                    colors.Add((uint)bitmap.GetPixel(x, y));
                }
            }

            colors.Count.ShouldBe(2); // only black and white
        });

        (await ScalarAsync<Guid>("SELECT logo_asset_id FROM organization.business_settings")).ShouldBe(originalId);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.assets")).ShouldBe(2);

        // Replacing the logo deletes the previous assets.
        var replaced = await admin.SendAsync(Logo(CreateJpeg(500, 500), "image/jpeg", "logo.jpg"));
        replaced.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadAsync(replaced))["content_type"]!.GetValue<string>().ShouldBe("image/jpeg");
        (await ScalarAsync<long>("SELECT count(*) FROM platform.assets")).ShouldBe(2);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.assets WHERE id = @id", ("id", originalId))).ShouldBe(0);
    }

    [Fact]
    public async Task An_SVG_logo_is_stored_as_is_without_a_monochrome_raster()
    {
        var admin = await CreateAdminClientAsync();
        var svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"100\" height=\"50\"><rect width=\"100\" height=\"50\"/></svg>"u8.ToArray();

        var response = await admin.SendAsync(Logo(svg, "image/svg+xml", "logo.svg"));

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var body = await ReadAsync(response);
        body["content_type"]!.GetValue<string>().ShouldBe("image/svg+xml");
        body["logo_mono_asset_id"].ShouldBeNull();
    }

    [Fact]
    public async Task Logos_over_1MB_are_422_LOGO_TOO_LARGE()
    {
        var admin = await CreateAdminClientAsync();
        var big = new byte[1024 * 1024 + 10];
        CreatePng(10, 10).CopyTo(big, 0);

        var response = await admin.SendAsync(Logo(big, "image/png", "big.png"));

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await ReadAsync(response))["code"]!.GetValue<string>().ShouldBe("LOGO_TOO_LARGE");
        (await ScalarAsync<long>("SELECT count(*) FROM platform.assets")).ShouldBe(0);
    }

    [Theory]
    [InlineData("image/gif")]
    [InlineData("application/pdf")]
    public async Task Other_types_are_422_LOGO_INVALID_TYPE_even_when_the_declared_type_lies(string declared)
    {
        var admin = await CreateAdminClientAsync();
        var gif = "GIF89a\x01\0\x01\0\0\0\0;"u8.ToArray();

        var response = await admin.SendAsync(Logo(gif, declared == "image/gif" ? "image/gif" : "image/png", "logo.png"));

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await ReadAsync(response))["code"]!.GetValue<string>().ShouldBe("LOGO_INVALID_TYPE");
    }

    [Fact]
    public async Task A_corrupt_png_and_an_svg_with_scripts_are_rejected()
    {
        var admin = await CreateAdminClientAsync();
        var corrupt = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4, 5 };
        (await admin.SendAsync(Logo(corrupt, "image/png", "a.png"))).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        var evil = "<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>"u8.ToArray();
        var response = await admin.SendAsync(Logo(evil, "image/svg+xml", "a.svg"));
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await ReadAsync(response))["code"]!.GetValue<string>().ShouldBe("LOGO_INVALID_TYPE");
    }
}
