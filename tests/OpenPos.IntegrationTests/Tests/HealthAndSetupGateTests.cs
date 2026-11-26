// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Net;
using System.Text.Json;
using OpenPos.IntegrationTests.Infrastructure;

namespace OpenPos.IntegrationTests.Tests;

public sealed class HealthAndSetupGateTests(OpenPosFixture fixture) : ApiTestBase(fixture)
{
    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task Health_endpoints_answer_200_before_setup(string path)
    {
        var response = await Client.GetAsync(path);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Ready_reports_unhealthy_when_a_migration_is_pending()
    {
        // Rolling the history back by one row simulates a pending migration; the check must notice it.
        var lastMigration = await ScalarAsync<string>("SELECT max(migration_id) FROM platform.__ef_migrations_history");
        var removed = await ExecuteSqlAsync("DELETE FROM platform.__ef_migrations_history WHERE migration_id = (SELECT max(migration_id) FROM platform.__ef_migrations_history)");
        try
        {
            removed.ShouldBe(1);
            (await Client.GetAsync("/health/ready")).StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
            (await Client.GetAsync("/health/live")).StatusCode.ShouldBe(HttpStatusCode.OK);
        }
        finally
        {
            await ExecuteSqlAsync("INSERT INTO platform.__ef_migrations_history (migration_id, product_version) VALUES (@id, '10.0.15') ON CONFLICT DO NOTHING", ("id", lastMigration));
        }

        (await Client.GetAsync("/health/ready")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Non_whitelisted_routes_return_423_SETUP_REQUIRED_until_setup_completes()
    {
        var response = await Client.GetAsync("/api/v1/no-such-route");

        response.StatusCode.ShouldBe((HttpStatusCode)423);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        body.RootElement.GetProperty("code").GetString().ShouldBe("SETUP_REQUIRED");
        body.RootElement.GetProperty("status").GetInt32().ShouldBe(423);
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
        response.StatusCode.ShouldNotBe((HttpStatusCode)423);
    }

    [Fact]
    public async Task Once_setup_is_completed_the_gate_opens()
    {
        await SetSetupCompletedAsync();

        var response = await Client.GetAsync("/api/v1/no-such-route");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound); // no such route, but no longer locked
    }

    [Fact]
    public async Task OpenApi_document_is_3_1_and_documents_permissions_and_headers()
    {
        var json = await Client.GetStringAsync("/api/v1/openapi.json");
        using var doc = JsonDocument.Parse(json);

        doc.RootElement.GetProperty("openapi").GetString()!.ShouldStartWith("3.1");
        var patch = doc.RootElement.GetProperty("paths").GetProperty("/api/v1/_probe/items/{id}").GetProperty("patch");
        patch.GetProperty("x-permission").GetString().ShouldBe("catalog.products.update");
        patch.GetProperty("parameters").EnumerateArray().Select(p => p.GetProperty("name").GetString()).ShouldContain("If-Match");
        var idempotent = doc.RootElement.GetProperty("paths").GetProperty("/api/v1/_probe/idempotent").GetProperty("post");
        idempotent.GetProperty("parameters").EnumerateArray().Select(p => p.GetProperty("name").GetString()).ShouldContain("Idempotency-Key");
    }
}
