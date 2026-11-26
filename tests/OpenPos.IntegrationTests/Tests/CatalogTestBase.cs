// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using OpenPos.IntegrationTests.Infrastructure;
using OpenPos.Modules.Catalog.Application.Abstractions;

namespace OpenPos.IntegrationTests.Tests;

/// <summary>Helpers shared by the catalog test classes: everything is created through the public API.</summary>
public abstract class CatalogTestBase(OpenPosFixture fixture) : ApiTestBase(fixture)
{
    protected static async Task<JsonNode> ReadAsync(HttpResponseMessage response) => JsonNode.Parse(await response.Content.ReadAsStringAsync())!;

    protected static async Task<string> CodeOf(HttpResponseMessage response) => (await ReadAsync(response))["code"]!.GetValue<string>();

    protected static string ETagOf(HttpResponseMessage response) => response.Headers.ETag!.Tag;

    protected async Task<JsonNode> CreatedAsync(HttpClient client, string url, object body)
    {
        var response = await client.PostAsJsonAsync(url, body, Json);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return await ReadAsync(response);
    }

    protected async Task<HttpResponseMessage> PatchAsync(HttpClient client, string url, object body, string version)
    {
        using var request = new HttpRequestMessage(HttpMethod.Patch, url) { Content = JsonContent.Create(body, options: Json) };
        request.Headers.TryAddWithoutValidation("If-Match", version);
        return await client.SendAsync(request);
    }

    protected async Task<HttpResponseMessage> PutAsync(HttpClient client, string url, object body, string? version)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, url) { Content = JsonContent.Create(body, options: Json) };
        if (version is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", version);
        }

        return await client.SendAsync(request);
    }

    protected Task<JsonNode> CreateCategoryAsync(HttpClient admin, string name, Guid? parentId = null, Guid? taxProfileId = null, string? codePrefix = null) =>
        CreatedAsync(admin, "/api/v1/categories", new { name, parent_id = parentId, tax_profile_id = taxProfileId, code_prefix = codePrefix });

    protected Task<JsonNode> CreateProductAsync(
        HttpClient admin,
        string name,
        string price = "3500.0000",
        string? sku = null,
        Guid? categoryId = null,
        string[]? barcodes = null,
        Guid? taxProfileId = null,
        string sellBy = "UNIT",
        string? uom = null,
        bool allowZeroPrice = false,
        string cost = "1000.0000",
        bool trackStock = true) =>
        CreatedAsync(admin, "/api/v1/products", new
        {
            name,
            category_id = categoryId,
            tax_profile_id = taxProfileId,
            sell_by = sellBy,
            uom,
            allow_zero_price = allowZeroPrice,
            track_stock = trackStock,
            variant = new
            {
                sku,
                price,
                cost,
                barcodes = barcodes?.Select(code => new { code }).ToArray(),
            },
        });

    protected async Task<JsonNode> CreateTaxRateAsync(HttpClient admin, string name, decimal rate, string? fiscalCode = "01", string? from = null, string? to = null) =>
        await CreatedAsync(admin, "/api/v1/tax-rates", new { name, type = "PERCENT", rate = rate.ToString(System.Globalization.CultureInfo.InvariantCulture), fiscal_code = fiscalCode, valid_from = from, valid_to = to });

    protected Task<JsonNode> CreateTaxProfileAsync(HttpClient admin, string name, IEnumerable<Guid>? rateIds = null, bool? isDefault = null) =>
        CreatedAsync(admin, "/api/v1/tax-profiles", new { name, rate_ids = rateIds?.ToArray() ?? [], is_default = isDefault });

    /// <summary>Runs the pending import jobs (validation or application) synchronously, like one pass of the worker.</summary>
    protected Task<int> RunImportJobsAsync() => WithScopeAsync(sp => sp.GetRequiredService<IImportJobProcessor>().ProcessPendingAsync());

    protected async Task<JsonNode> UploadCsvAsync(HttpClient admin, string csv, string mode = "UPSERT", string? delimiter = null, bool skipInvalid = false, bool createCategories = false, byte[]? bytes = null)
    {
        var response = await UploadRawAsync(admin, bytes ?? Encoding.UTF8.GetBytes(csv), mode, delimiter, skipInvalid, createCategories);
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync());
        return await ReadAsync(response);
    }

    protected static async Task<HttpResponseMessage> UploadRawAsync(HttpClient admin, byte[] bytes, string mode = "UPSERT", string? delimiter = null, bool skipInvalid = false, bool createCategories = false)
    {
        using var form = new MultipartFormDataContent
        {
            { new ByteArrayContent(bytes), "file", "products.csv" },
            { new StringContent(mode), "mode" },
            { new StringContent(skipInvalid ? "true" : "false"), "skip_invalid" },
            { new StringContent(createCategories ? "true" : "false"), "create_missing_categories" },
        };
        if (delimiter is not null)
        {
            form.Add(new StringContent(delimiter), "delimiter");
        }

        return await admin.PostAsync("/api/v1/imports/products", form);
    }

    protected async Task<JsonNode> GetJobAsync(HttpClient admin, Guid id) => await ReadAsync(await admin.GetAsync($"/api/v1/imports/{id}"));

    protected const string CsvHeader = "sku,name,category_path,barcode,price,cost,tax_profile,track_stock,sell_by,uom,low_stock_threshold,status\n";
}
