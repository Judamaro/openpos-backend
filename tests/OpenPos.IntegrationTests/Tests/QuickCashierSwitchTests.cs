// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CFG-03 Gherkin 1 ("cambio rápido de cajero"): a second cashier signs in by PIN on the same paired terminal and sells in the open session.</summary>
[Collection(ApiCollection.Name)]
public sealed class QuickCashierSwitchTests(OpenPosFixture fixture) : CheckoutTestBase(fixture)
{
    private async Task<HttpClient> PinClientAsync(string deviceToken, TestUser user)
    {
        var client = NewClient();
        client.DefaultRequestHeaders.Add("X-Device-Token", deviceToken);
        var login = await client.PostAsJsonAsync("/api/v1/auth/pin-login", new { username = user.Username, pin = user.Pin }, Json);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await ReadAsync(login))["access_token"]!.GetValue<string>());
        return client;
    }

    [Fact]
    public async Task PinLogin_OfASecondCashierOnTheSameTerminal_SellsInTheSessionOfTheFirstOne()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await PutLatestAsync(admin, $"/api/v1/registers/{setup.RegisterId}/cash-settings", new { allow_shared_session = true })).StatusCode);
        var (_, deviceToken) = await PairTerminalAsync(admin, setup.RegisterId);
        var ana = await CreateUserAsync("cajero", "ana");
        var luis = await CreateUserAsync("cajero", "luis");
        var anaClient = await PinClientAsync(deviceToken, ana);
        var session = await OpenAsync(anaClient, setup.RegisterId);

        var luisClient = await PinClientAsync(deviceToken, luis);
        var sale = await NewSaleAsync(luisClient);

        var current = await GetOkAsync(admin, $"/api/v1/cash-sessions/{IdOf(session)}");
        Assert.True(session["allow_shared"]!.GetValue<bool>());
        Assert.Equal("OPEN", current["status"]!.GetValue<string>());
        Assert.Equal(ana.Id, current["opened_by"]!.GetValue<Guid>());
        Assert.Equal(luis.Id, sale["cashier_id"]!.GetValue<Guid>());
        Assert.Equal(IdOf(session), sale["cash_session_id"]!.GetValue<Guid>());

        // The session of Ana is still hers: Luis can sell but the closing and the expected cash stay with the session.
        var product = await PlainProductAsync("Pan", "1500.0000");
        var done = await CompleteAsync(luisClient, await AddAsync(luisClient, sale, product, "1"), CashPayment("1500.0000"));
        Assert.Equal("COMPLETED", done["status"]!.GetValue<string>());
        Assert.Equal(IdOf(session), done["cash_session_id"]!.GetValue<Guid>());
        Assert.Equal(luis.Id, done["cashier_id"]!.GetValue<Guid>());
        Assert.Equal("OPEN", (await GetOkAsync(admin, $"/api/v1/cash-sessions/{IdOf(session)}"))["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task PinLogin_OfASecondCashierWhenSharingIsDisabled_IsRefusedWithForbidden()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var (_, deviceToken) = await PairTerminalAsync(admin, setup.RegisterId);
        var ana = await CreateUserAsync("cajero", "ana");
        var luis = await CreateUserAsync("cajero", "luis");
        var anaClient = await PinClientAsync(deviceToken, ana);
        var session = await OpenAsync(anaClient, setup.RegisterId);
        Assert.False(session["allow_shared"]!.GetValue<bool>());

        var luisClient = await PinClientAsync(deviceToken, luis);
        var response = await luisClient.PostAsJsonAsync("/api/v1/sales", new { }, Json);

        Assert.Equal((HttpStatusCode.Forbidden, "FORBIDDEN"), await FailureAsync(response));
        Assert.Equal("cash.session.use_shared", (await ReadAsync(response))["detail"]!.GetValue<string>());
        Assert.Equal(0, await CountAsync("sales.sales"));
        Assert.Equal(ana.Id, (await GetOkAsync(admin, $"/api/v1/cash-sessions/{IdOf(session)}"))["opened_by"]!.GetValue<Guid>());
    }
}
