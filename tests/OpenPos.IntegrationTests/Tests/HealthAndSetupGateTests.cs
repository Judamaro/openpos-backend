// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

public sealed class HealthAndSetupGateTests(OpenPosFixture fixture) : ApiTestBase(fixture)
{
    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task Health_endpoints_answer_200_before_setup(string path)
    {
        var response = await Client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Version_endpoint_answers_200_anonymously_before_setup()
    {
        var response = await Client.GetAsync("/api/v1/system/version");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(AppVersion.Version, body.RootElement.GetProperty("version").GetString());
        Assert.Equal("v1", body.RootElement.GetProperty("api_version").GetString());
        Assert.True(body.RootElement.TryGetProperty("commit", out _));
        Assert.DoesNotContain('+', body.RootElement.GetProperty("version").GetString()!);
    }

    [Fact]
    public async Task Ready_reports_unhealthy_when_a_migration_is_pending()
    {
        // Rolling the history back by one row simulates a pending migration; the check must notice it.
        var lastMigration = await ScalarAsync<string>("SELECT max(migration_id) FROM platform.__ef_migrations_history");
        var removed = await ExecuteSqlAsync("DELETE FROM platform.__ef_migrations_history WHERE migration_id = (SELECT max(migration_id) FROM platform.__ef_migrations_history)");
        try
        {
            Assert.Equal(1, removed);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await Client.GetAsync("/health/ready")).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync("/health/live")).StatusCode);
        }
        finally
        {
            await ExecuteSqlAsync("INSERT INTO platform.__ef_migrations_history (migration_id, product_version) VALUES (@id, '10.0.15') ON CONFLICT DO NOTHING", ("id", lastMigration));
        }

        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync("/health/ready")).StatusCode);
    }

    [Fact]
    public async Task Non_whitelisted_routes_return_423_SETUP_REQUIRED_until_setup_completes()
    {
        var response = await Client.GetAsync("/api/v1/no-such-route");

        Assert.Equal((HttpStatusCode)423, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType!.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("SETUP_REQUIRED", body.RootElement.GetProperty("code").GetString());
        Assert.Equal(423, body.RootElement.GetProperty("status").GetInt32());
    }

    [Theory]
    [InlineData("/api/v1/setup/status")]
    [InlineData("/api/v1/auth/login")]
    [InlineData("/api/v1/openapi.json")]
    [InlineData("/docs/")]
    [InlineData("/health/ready")]
    public async Task Whitelisted_routes_are_not_blocked_by_the_gate(string path)
    {
        var response = await Client.GetAsync(path);
        Assert.NotEqual((HttpStatusCode)423, response.StatusCode);
    }

    [Fact]
    public async Task Once_setup_is_completed_the_gate_opens()
    {
        await SetSetupCompletedAsync();

        var response = await Client.GetAsync("/api/v1/no-such-route");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode); // no such route, but no longer locked
    }

    [Fact]
    public async Task OpenApi_document_is_3_1_and_documents_permissions_and_headers()
    {
        var json = await Client.GetStringAsync("/api/v1/openapi.json");
        using var doc = JsonDocument.Parse(json);

        Assert.StartsWith("3.1", doc.RootElement.GetProperty("openapi").GetString()!);
        var patch = doc.RootElement.GetProperty("paths").GetProperty("/api/v1/_probe/items/{id}").GetProperty("patch");
        Assert.Equal("catalog.products.update", patch.GetProperty("x-permission").GetString());
        Assert.Contains("If-Match", patch.GetProperty("parameters").EnumerateArray().Select(parameter => parameter.GetProperty("name").GetString()));
        var idempotent = doc.RootElement.GetProperty("paths").GetProperty("/api/v1/_probe/idempotent").GetProperty("post");
        Assert.Contains("Idempotency-Key", idempotent.GetProperty("parameters").EnumerateArray().Select(parameter => parameter.GetProperty("name").GetString()));
    }
}
