// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

public sealed class AuthorizationTests(OpenPosFixture fixture) : ApiTestBase(fixture)
{
    [Fact]
    public async Task Public_endpoints_need_no_token()
    {
        await SetSetupCompletedAsync();
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync("/api/v1/_probe/public")).StatusCode);
    }

    [Fact]
    public async Task Authenticated_endpoints_answer_401_without_a_token_and_200_with_one()
    {
        await SetSetupCompletedAsync();

        var anonymous = await Client.GetAsync("/api/v1/_probe/me");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal("UNAUTHENTICATED", JsonDocument.Parse(await anonymous.Content.ReadAsStringAsync()).RootElement.GetProperty("code").GetString());

        var userId = Guid.CreateVersion7();
        using var client = CreateAuthenticatedClient(userId);
        var response = await client.GetAsync("/api/v1/_probe/me");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(userId, JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("user_id").GetGuid());
    }

    [Fact]
    public async Task A_garbage_token_is_treated_as_unauthenticated()
    {
        await SetSetupCompletedAsync();
        using var client = Fixture.Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", "not.a.jwt");

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/_probe/me")).StatusCode);
    }

    [Fact]
    public async Task Missing_permission_is_403_FORBIDDEN_with_the_permission_as_detail()
    {
        await SetSetupCompletedAsync();
        using var client = CreateAuthenticatedClient("catalog.products.update");

        var response = await client.GetAsync("/api/v1/_probe/secret");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("FORBIDDEN", problem.GetProperty("code").GetString());
        Assert.Equal("catalog.read", problem.GetProperty("detail").GetString());

        // Every denial is audited, sensitive or not (CFG-02 Gherkin 1).
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'security.permission_denied' AND after->>'permission' = 'catalog.read' AND after->>'is_sensitive' = 'false'")));
    }

    [Fact]
    public async Task Holding_the_permission_grants_access()
    {
        await SetSetupCompletedAsync();
        using var client = CreateAuthenticatedClient("catalog.read", "sales.create");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/_probe/secret")).StatusCode);
    }

    [Fact]
    public async Task Denied_attempts_on_sensitive_permissions_are_audited()
    {
        await SetSetupCompletedAsync();
        var userId = Guid.CreateVersion7();
        using var client = CreateAuthenticatedClient(userId, "sales.create");

        var response = await client.PostAsync("/api/v1/_probe/sensitive", null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'security.permission_denied' AND actor_id = @a", ("a", userId))));
        Assert.Contains("sales.void", (await ScalarAsync<string>("SELECT after::text FROM platform.audit_log WHERE actor_id = @a", ("a", userId)))!);
    }

    [Fact]
    public async Task Endpoints_without_a_declared_policy_fail_closed()
    {
        await SetSetupCompletedAsync();
        using var client = CreateAuthenticatedClient("catalog.read");

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/_probe/nopolicy")).StatusCode);
    }
}
