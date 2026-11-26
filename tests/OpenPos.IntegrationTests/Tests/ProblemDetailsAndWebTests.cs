// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using OpenPos.IntegrationTests.Infrastructure;
using OpenPos.SharedKernel;

namespace OpenPos.IntegrationTests.Tests;

public sealed class ProblemDetailsAndWebTests(OpenPosFixture fixture) : ApiTestBase(fixture)
{
    private static async Task<JsonElement> ReadProblemAsync(HttpResponseMessage response)
    {
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
    }

    [Fact]
    public async Task Problem_details_have_the_documented_shape()
    {
        var response = await Client.GetAsync("/api/v1/products");

        var problem = await ReadProblemAsync(response);
        problem.GetProperty("type").GetString().ShouldBe("https://openpos.dev/errors/setup-required");
        problem.GetProperty("title").GetString().ShouldBe("Se requiere la configuración inicial");
        problem.GetProperty("status").GetInt32().ShouldBe(423);
        problem.GetProperty("code").GetString().ShouldBe("SETUP_REQUIRED");
        problem.GetProperty("instance").GetString().ShouldBe("/api/v1/products");
        problem.GetProperty("request_id").GetString().ShouldBe(response.Headers.GetValues("X-Request-Id").Single());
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

        (await ReadProblemAsync(response)).GetProperty("title").GetString().ShouldBe(expectedTitle);
        response.Content.Headers.ContentLanguage.ShouldContain(language);
    }

    [Fact]
    public async Task Request_id_is_propagated_or_generated()
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        request.Headers.Add("X-Request-Id", "client-req-123");
        (await Client.SendAsync(request)).Headers.GetValues("X-Request-Id").Single().ShouldBe("client-req-123");

        using var evil = new HttpRequestMessage(HttpMethod.Get, "/health/live");
        evil.Headers.Add("X-Request-Id", "bad id with spaces");
        var generated = (await Client.SendAsync(evil)).Headers.GetValues("X-Request-Id").Single();
        generated.ShouldNotBe("bad id with spaces");
        generated.Length.ShouldBeGreaterThan(10);
    }

    [Fact]
    public async Task Unhandled_exceptions_become_500_without_leaking_details()
    {
        await SetSetupCompletedAsync();

        var response = await Client.GetAsync("/api/v1/_probe/boom");

        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        var problem = await ReadProblemAsync(response);
        problem.GetProperty("code").GetString().ShouldBe("INTERNAL_ERROR");
        problem.ToString().ShouldNotContain("sensitive internal detail");
    }

    [Fact]
    public async Task Domain_exceptions_map_to_their_error()
    {
        await SetSetupCompletedAsync();

        var response = await Client.GetAsync("/api/v1/_probe/domain-error");

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadProblemAsync(response)).GetProperty("code").GetString().ShouldBe("LAST_ADMIN");
    }

    [Fact]
    public async Task Malformed_json_is_a_400_VALIDATION_FAILED()
    {
        await SetSetupCompletedAsync();

        var response = await Client.PostAsync("/api/v1/_probe/bad-json", new StringContent("{ not json", Encoding.UTF8, "application/json"));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ReadProblemAsync(response)).GetProperty("code").GetString().ShouldBe(ErrorCodes.ValidationFailed);
    }

    [Fact]
    public async Task If_Match_is_required_and_the_ETag_is_returned()
    {
        await SetSetupCompletedAsync();
        using var client = CreateAuthenticatedClient("catalog.products.update");
        var id = Guid.CreateVersion7();

        var missing = await client.PatchAsync($"/api/v1/_probe/items/{id}", null);
        missing.StatusCode.ShouldBe((HttpStatusCode)428);
        (await ReadProblemAsync(missing)).GetProperty("code").GetString().ShouldBe("PRECONDITION_REQUIRED");

        using var request = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/_probe/items/{id}");
        request.Headers.TryAddWithoutValidation("If-Match", "\"3\"");
        var ok = await client.SendAsync(request);
        ok.StatusCode.ShouldBe(HttpStatusCode.OK);
        ok.Headers.ETag!.Tag.ShouldBe("\"4\"");

        using var bad = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/_probe/items/{id}");
        bad.Headers.TryAddWithoutValidation("If-Match", "abc");
        (await client.SendAsync(bad)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Json_is_snake_case_with_upper_snake_enums_and_decimal_strings()
    {
        await SetSetupCompletedAsync();
        using var client = CreateAuthenticatedClient("catalog.products.update");
        using var request = new HttpRequestMessage(HttpMethod.Patch, $"/api/v1/_probe/items/{Guid.CreateVersion7()}");
        request.Headers.TryAddWithoutValidation("If-Match", "1");

        var body = JsonDocument.Parse(await (await client.SendAsync(request)).Content.ReadAsStringAsync()).RootElement;

        body.GetProperty("price").GetString().ShouldBe("12500.0000");
        body.GetProperty("quantity").GetString().ShouldBe("1.500");
        body.GetProperty("color").GetString().ShouldBe("DARK_RED");
        body.GetProperty("version").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task Money_input_accepts_strings_and_rejects_excess_decimals()
    {
        await SetSetupCompletedAsync();
        using var client = CreateAuthenticatedClient();
        var id = Guid.CreateVersion7();

        var ok = await client.PostAsJsonAsync("/api/v1/_probe/item-input", new { id, version = 1, price = "10.5", quantity = "2", color = "RED" });
        ok.StatusCode.ShouldBe(HttpStatusCode.OK);
        JsonDocument.Parse(await ok.Content.ReadAsStringAsync()).RootElement.GetProperty("price").GetString().ShouldBe("10.5000");

        var tooMany = await client.PostAsJsonAsync("/api/v1/_probe/item-input", new { id, version = 1, price = "10.12345", quantity = "2", color = "RED" });
        tooMany.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Validation_failures_list_fields_in_snake_case()
    {
        await SetSetupCompletedAsync();
        using var client = CreateAuthenticatedClient();

        var response = await client.PostAsJsonAsync("/api/v1/_probe/validated", new { name = "", quantity = 0 });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var problem = await ReadProblemAsync(response);
        problem.GetProperty("code").GetString().ShouldBe("VALIDATION_FAILED");
        var fields = problem.GetProperty("errors").EnumerateArray().Select(e => e.GetProperty("field").GetString()).ToList();
        fields.ShouldBe(["name", "quantity"], ignoreOrder: true);
        Counter.Count.ShouldBe(0);
    }

    [Fact]
    public async Task A_card_number_in_free_text_is_rejected_and_the_handler_never_runs()
    {
        await SetSetupCompletedAsync();
        using var client = CreateAuthenticatedClient();

        var response = await client.PostAsJsonAsync("/api/v1/_probe/note", new { note = "ref 4111 1111 1111 1111" });

        response.StatusCode.ShouldBe((HttpStatusCode)422);
        var raw = await response.Content.ReadAsStringAsync();
        JsonDocument.Parse(raw).RootElement.GetProperty("code").GetString().ShouldBe("SENSITIVE_DATA_REJECTED");
        raw.ShouldNotContain("4111");
        Counter.Count.ShouldBe(0);

        (await client.PostAsJsonAsync("/api/v1/_probe/note", new { note = "ref 482913" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        Counter.Count.ShouldBe(1);
    }
}
