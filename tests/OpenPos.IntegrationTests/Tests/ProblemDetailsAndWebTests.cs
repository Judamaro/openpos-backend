// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

public sealed class ProblemDetailsAndWebTests(OpenPosFixture fixture) : ApiTestBase(fixture)
{
    private static async Task<JsonElement> ReadProblemAsync(HttpResponseMessage response)
    {
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
    }

    [Fact]
    public async Task Problem_details_have_the_documented_shape()
    {
        var response = await Client.GetAsync("/api/v1/products");

        var problem = await ReadProblemAsync(response);
        Assert.Equal("https://openpos.dev/errors/setup-required", problem.GetProperty("type").GetString());
        Assert.Equal("Se requiere la configuración inicial", problem.GetProperty("title").GetString());
        Assert.Equal(423, problem.GetProperty("status").GetInt32());
        Assert.Equal("SETUP_REQUIRED", problem.GetProperty("code").GetString());
        Assert.Equal("/api/v1/products", problem.GetProperty("instance").GetString());
        Assert.Equal(response.Headers.GetValues("X-Request-Id").Single(), problem.GetProperty("request_id").GetString());
    }

    [Theory]
    [InlineData("en", "Initial setup is required", "en")]
    [InlineData("en-US,en;q=0.9,es;q=0.8", "Initial setup is required", "en")]
    [InlineData("es-CO", "Se requiere la configuración inicial", "es")]
    [InlineData("fr-FR", "Se requiere la configuración inicial", "es")]
    [InlineData("fr;q=1, en;q=0.5", "Initial setup is required", "en")]
    [InlineData("", "Se requiere la configuración inicial", "es")]
    public async Task Title_is_localized_by_Accept_Language_and_falls_back_to_Spanish(string acceptLanguage, string expectedTitle, string language)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/products");
        if (acceptLanguage.Length > 0)
        {
            request.Headers.TryAddWithoutValidation("Accept-Language", acceptLanguage);
        }

        var response = await Client.SendAsync(request);

        Assert.Equal(expectedTitle, (await ReadProblemAsync(response)).GetProperty("title").GetString());
        Assert.Contains(language, response.Content.Headers.ContentLanguage);
    }

    [Fact]
    public async Task Request_id_is_propagated_or_generated()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.Add("X-Request-Id", "client-req-123");
        Assert.Equal("client-req-123", (await Client.SendAsync(request)).Headers.GetValues("X-Request-Id").Single());

        using var evil = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        evil.Headers.Add("X-Request-Id", "bad id with spaces");
        var generated = (await Client.SendAsync(evil)).Headers.GetValues("X-Request-Id").Single();
        Assert.NotEqual("bad id with spaces", generated);
        Assert.True(generated.Length > 10);
    }

    [Fact]
    public async Task Unhandled_exceptions_become_500_without_leaking_details()
    {
        await SetSetupCompletedAsync();

        var response = await Client.GetAsync("/api/v1/_probe/boom");

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var problem = await ReadProblemAsync(response);
        Assert.Equal("INTERNAL_ERROR", problem.GetProperty("code").GetString());
        Assert.DoesNotContain("sensitive internal detail", problem.ToString());
    }

    [Fact]
    public async Task Domain_exceptions_map_to_their_error()
    {
        await SetSetupCompletedAsync();

        var response = await Client.GetAsync("/api/v1/_probe/domain-error");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("LAST_ADMIN", (await ReadProblemAsync(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Malformed_json_is_a_400_VALIDATION_FAILED()
    {
        await SetSetupCompletedAsync();

        var response = await Client.PostAsync("/api/v1/_probe/bad-json", new StringContent("{ not json", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(ErrorCodes.ValidationFailed, (await ReadProblemAsync(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task If_Match_is_required_and_the_ETag_is_returned()
    {
        await SetSetupCompletedAsync();
        using var client = CreateAuthenticatedClient("catalog.products.update");
        var id = Guid.CreateVersion7();

        var missing = await client.PatchAsync($"/api/v1/_probe/items/{id}", null);
        Assert.Equal((HttpStatusCode)428, missing.StatusCode);
        Assert.Equal("PRECONDITION_REQUIRED", (await ReadProblemAsync(missing)).GetProperty("code").GetString());

        using var request = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/_probe/items/{id}");
        request.Headers.TryAddWithoutValidation("If-Match", "\"3\"");
        var ok = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("\"4\"", ok.Headers.ETag!.Tag);

        using var bad = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/_probe/items/{id}");
        bad.Headers.TryAddWithoutValidation("If-Match", "abc");
        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(bad)).StatusCode);
    }

    [Fact]
    public async Task Json_is_snake_case_with_upper_snake_enums_and_decimal_strings()
    {
        await SetSetupCompletedAsync();
        using var client = CreateAuthenticatedClient("catalog.products.update");
        using var request = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/_probe/items/{Guid.CreateVersion7()}");
        request.Headers.TryAddWithoutValidation("If-Match", "1");

        var body = JsonDocument.Parse(await (await client.SendAsync(request)).Content.ReadAsStringAsync()).RootElement;

        Assert.Equal("12500.0000", body.GetProperty("price").GetString());
        Assert.Equal("1.500", body.GetProperty("quantity").GetString());
        Assert.Equal("DARK_RED", body.GetProperty("color").GetString());
        Assert.Equal(2, body.GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task Money_input_accepts_strings_and_rejects_excess_decimals()
    {
        await SetSetupCompletedAsync();
        using var client = CreateAuthenticatedClient();
        var id = Guid.CreateVersion7();

        var ok = await client.PostAsJsonAsync("/api/v1/_probe/item-input", new { id, version = 1, price = "10.5", quantity = "2", color = "RED" });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("10.5000", JsonDocument.Parse(await ok.Content.ReadAsStringAsync()).RootElement.GetProperty("price").GetString());

        var tooMany = await client.PostAsJsonAsync("/api/v1/_probe/item-input", new { id, version = 1, price = "10.12345", quantity = "2", color = "RED" });
        Assert.Equal(HttpStatusCode.BadRequest, tooMany.StatusCode);
    }

    [Fact]
    public async Task Validation_failures_list_fields_in_snake_case()
    {
        await SetSetupCompletedAsync();
        using var client = CreateAuthenticatedClient();

        var response = await client.PostAsJsonAsync("/api/v1/_probe/validated", new { name = "", quantity = 0 });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await ReadProblemAsync(response);
        Assert.Equal("VALIDATION_FAILED", problem.GetProperty("code").GetString());
        var fields = problem.GetProperty("errors").EnumerateArray().Select(error => error.GetProperty("field").GetString()).ToList();
        Assert.Equivalent(new[] { "name", "quantity" }, fields);
        Assert.Equal(0, Counter.Count);
    }

    [Fact]
    public async Task A_card_number_in_free_text_is_rejected_and_the_handler_never_runs()
    {
        await SetSetupCompletedAsync();
        using var client = CreateAuthenticatedClient();

        var response = await client.PostAsJsonAsync("/api/v1/_probe/note", new { note = "ref 4111 1111 1111 1111" });

        Assert.Equal((HttpStatusCode)422, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.Equal("SENSITIVE_DATA_REJECTED", JsonDocument.Parse(raw).RootElement.GetProperty("code").GetString());
        Assert.DoesNotContain("4111", raw);
        Assert.Equal(0, Counter.Count);

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/_probe/note", new { note = "ref 482913" })).StatusCode);
        Assert.Equal(1, Counter.Count);
    }
}
