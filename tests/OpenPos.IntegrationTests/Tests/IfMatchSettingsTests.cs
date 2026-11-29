// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>0.1: the PUT/PATCH routes of users' roles, stock thresholds and the inventory, backup and register cash settings require If-Match (ETag).</summary>
[Collection(ApiCollection.Name)]
public sealed class IfMatchSettingsTests(OpenPosFixture fixture) : InventoryTestBase(fixture)
{
    private static Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string url, object body, string? ifMatch)
    {
        var request = new HttpRequestMessage(method, url) { Content = JsonContent.Create(body, options: Json) };
        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return client.SendAsync(request);
    }

    private static async Task<string> CodeAsync(HttpResponseMessage response) => (await ReadAsync(response))["code"]!.GetValue<string>();

    [Fact]
    public async Task PutUserRoles_WithoutStaleOrCurrentVersion_ReturnsPreconditionRequiredVersionMismatchAndOk()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var user = await CreateUserAsync("cajero", "rol");
        var url = $"/api/v1/users/{user.Id}/roles";
        var body = new { roles = new[] { new { role_code = "supervisor", branch_id = setup.BranchId } } };
        var current = ETagOf(await admin.GetAsync($"/api/v1/users/{user.Id}"));

        var missing = await SendAsync(admin, HttpMethod.Put, url, body, null);
        var stale = await SendAsync(admin, HttpMethod.Put, url, body, "\"999\"");
        var ok = await SendAsync(admin, HttpMethod.Put, url, body, current);

        Assert.Equal(((HttpStatusCode)428, "PRECONDITION_REQUIRED"), (missing.StatusCode, await CodeAsync(missing)));
        Assert.Equal((HttpStatusCode.PreconditionFailed, "VERSION_MISMATCH"), (stale.StatusCode, await CodeAsync(stale)));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.NotEqual(current, ETagOf(ok));
        Assert.Equal((HttpStatusCode.PreconditionFailed, "VERSION_MISMATCH"), ((await SendAsync(admin, HttpMethod.Put, url, body, current)).StatusCode, "VERSION_MISMATCH"));
    }

    [Fact]
    public async Task PatchStockThreshold_WithoutStaleOrCurrentVersion_ReturnsPreconditionRequiredVersionMismatchAndOk()
    {
        var (admin, branch) = await AdminAndBranchAsync();
        var item = await CreateVariantAsync(admin, "Umbral if-match");
        await ReceiveAsync(admin, branch, item.Id, "10");
        var url = $"/api/v1/stock/{item.Id}/threshold?branch_id={branch}";
        var level = (await ReadAsync(await admin.GetAsync($"/api/v1/stock?branch_id={branch}")))["data"]!.AsArray().Single(node => node!["variant_id"]!.GetValue<Guid>() == item.Id)!;
        var current = $"\"{level["version"]!.GetValue<int>()}\"";

        var missing = await SendAsync(admin, HttpMethod.Patch, url, new { low_stock_threshold = 3 }, null);
        var stale = await SendAsync(admin, HttpMethod.Patch, url, new { low_stock_threshold = 3 }, "\"999\"");
        var ok = await SendAsync(admin, HttpMethod.Patch, url, new { low_stock_threshold = 3 }, current);

        Assert.Equal(((HttpStatusCode)428, "PRECONDITION_REQUIRED"), (missing.StatusCode, await CodeAsync(missing)));
        Assert.Equal((HttpStatusCode.PreconditionFailed, "VERSION_MISMATCH"), (stale.StatusCode, await CodeAsync(stale)));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal(level["version"]!.GetValue<int>() + 1, (await ReadAsync(ok))["version"]!.GetValue<int>());
        Assert.Equal("3.000", (await ReadAsync(ok))["threshold_override"]!.GetValue<string>());
    }

    [Fact]
    public async Task PutInventorySettings_WithoutStaleOrCurrentVersion_ReturnsPreconditionRequiredVersionMismatchAndOk()
    {
        var admin = (await AdminAndBranchAsync()).Admin;
        var url = "/api/v1/settings/inventory";
        var initial = await admin.GetAsync(url);
        Assert.Equal("\"0\"", ETagOf(initial));

        var missing = await SendAsync(admin, HttpMethod.Put, url, new { adjustment_approval_threshold = "100000.0000" }, null);
        var stale = await SendAsync(admin, HttpMethod.Put, url, new { adjustment_approval_threshold = "100000.0000" }, "\"5\"");
        var first = await SendAsync(admin, HttpMethod.Put, url, new { adjustment_approval_threshold = "100000.0000" }, "\"0\"");
        var second = await SendAsync(admin, HttpMethod.Put, url, new { adjustment_approval_threshold = "200000.0000" }, ETagOf(first));
        var replay = await SendAsync(admin, HttpMethod.Put, url, new { adjustment_approval_threshold = "300000.0000" }, "\"1\"");

        Assert.Equal(((HttpStatusCode)428, "PRECONDITION_REQUIRED"), (missing.StatusCode, await CodeAsync(missing)));
        Assert.Equal((HttpStatusCode.PreconditionFailed, "VERSION_MISMATCH"), (stale.StatusCode, await CodeAsync(stale)));
        Assert.Equal("\"1\"", ETagOf(first));
        Assert.Equal("\"2\"", ETagOf(second));
        Assert.Equal((HttpStatusCode.PreconditionFailed, "VERSION_MISMATCH"), (replay.StatusCode, await CodeAsync(replay)));
        Assert.Equal("200000.0000", (await ReadAsync(await admin.GetAsync(url)))["adjustment_approval_threshold"]!.GetValue<string>());
    }

    [Fact]
    public async Task PutBackupSettings_WithoutStaleOrCurrentVersion_ReturnsPreconditionRequiredVersionMismatchAndOk()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var url = "/api/v1/settings/backups";
        var current = ETagOf(await admin.GetAsync(url));

        var missing = await SendAsync(admin, HttpMethod.Put, url, new { schedule_hour = 5 }, null);
        var stale = await SendAsync(admin, HttpMethod.Put, url, new { schedule_hour = 5 }, "\"999\"");
        var ok = await SendAsync(admin, HttpMethod.Put, url, new { schedule_hour = 5 }, current);

        Assert.Equal(((HttpStatusCode)428, "PRECONDITION_REQUIRED"), (missing.StatusCode, await CodeAsync(missing)));
        Assert.Equal((HttpStatusCode.PreconditionFailed, "VERSION_MISMATCH"), (stale.StatusCode, await CodeAsync(stale)));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.NotEqual(current, ETagOf(ok));
        Assert.Equal(5, (await ReadAsync(ok))["schedule_hour"]!.GetValue<int>());
    }

    [Fact]
    public async Task PutRegisterCashSettings_WithoutStaleOrCurrentVersion_ReturnsPreconditionRequiredVersionMismatchAndOk()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var url = $"/api/v1/registers/{setup.RegisterId}/cash-settings";
        Assert.Equal("\"0\"", ETagOf(await admin.GetAsync(url)));

        var missing = await SendAsync(admin, HttpMethod.Put, url, new { allow_shared_session = true }, null);
        var stale = await SendAsync(admin, HttpMethod.Put, url, new { allow_shared_session = true }, "\"7\"");
        var first = await SendAsync(admin, HttpMethod.Put, url, new { allow_shared_session = true }, "\"0\"");
        var second = await SendAsync(admin, HttpMethod.Put, url, new { allow_shared_session = false }, ETagOf(first));
        var replay = await SendAsync(admin, HttpMethod.Put, url, new { allow_shared_session = true }, ETagOf(first));

        Assert.Equal(((HttpStatusCode)428, "PRECONDITION_REQUIRED"), (missing.StatusCode, await CodeAsync(missing)));
        Assert.Equal((HttpStatusCode.PreconditionFailed, "VERSION_MISMATCH"), (stale.StatusCode, await CodeAsync(stale)));
        Assert.Equal("\"1\"", ETagOf(first));
        Assert.Equal("\"2\"", ETagOf(second));
        Assert.Equal((HttpStatusCode.PreconditionFailed, "VERSION_MISMATCH"), (replay.StatusCode, await CodeAsync(replay)));
    }
}
