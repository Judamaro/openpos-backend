// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Net;
using System.Text.Json;
using OpenPos.IntegrationTests.Infrastructure;

namespace OpenPos.IntegrationTests.Tests;

public sealed class AuthorizationTests(OpenPosFixture fixture) : ApiTestBase(fixture)
{
    [Fact]
    public async Task Public_endpoints_need_no_token()
    {
        await SetSetupCompletedAsync();
        (await Client.GetAsync("/api/v1/_probe/public")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Authenticated_endpoints_answer_401_without_a_token_and_200_with_one()
    {
        await SetSetupCompletedAsync();

        var anonymous = await Client.GetAsync("/api/v1/_probe/me");
        anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        JsonDocument.Parse(await anonymous.Content.ReadAsStringAsync()).RootElement.GetProperty("code").GetString().ShouldBe("UNAUTHENTICATED");

        var userId = Guid.CreateVersion7();
        using var client = CreateAuthenticatedClient(userId);
        var response = await client.GetAsync("/api/v1/_probe/me");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("user_id").GetGuid().ShouldBe(userId);
    }

    [Fact]
    public async Task A_garbage_token_is_treated_as_unauthenticated()
    {
        await SetSetupCompletedAsync();
        using var client = Fixture.Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", "not.a.jwt");

        (await client.GetAsync("/api/v1/_probe/me")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Missing_permission_is_403_FORBIDDEN_with_the_permission_as_detail()
    {
        await SetSetupCompletedAsync();
        using var client = CreateAuthenticatedClient("catalog.products.update");

        var response = await client.GetAsync("/api/v1/_probe/secret");

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        problem.GetProperty("code").GetString().ShouldBe("FORBIDDEN");
        problem.GetProperty("detail").GetString().ShouldBe("catalog.read");

        // A non-sensitive permission is not audited.
        (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log")).ShouldBe(0);
    }

    [Fact]
    public async Task Holding_the_permission_grants_access()
    {
        await SetSetupCompletedAsync();
        using var client = CreateAuthenticatedClient("catalog.read", "sales.create");
        (await client.GetAsync("/api/v1/_probe/secret")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Denied_attempts_on_sensitive_permissions_are_audited()
    {
        await SetSetupCompletedAsync();
        var userId = Guid.CreateVersion7();
        using var client = CreateAuthenticatedClient(userId, "sales.create");

        var response = await client.PostAsync("/api/v1/_probe/sensitive", null);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'security.permission.denied' AND actor_id = @a", ("a", userId))).ShouldBe(1);
        (await ScalarAsync<string>("SELECT after::text FROM platform.audit_log WHERE actor_id = @a", ("a", userId)))!.ShouldContain("sales.void");
    }

    [Fact]
    public async Task Endpoints_without_a_declared_policy_fail_closed()
    {
        await SetSetupCompletedAsync();
        using var client = CreateAuthenticatedClient("catalog.read");

        (await client.GetAsync("/api/v1/_probe/nopolicy")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }
}
