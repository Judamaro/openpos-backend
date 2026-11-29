// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CFG-01 / CFG-04: the first-run wizard, the SetupGate and the transactional rollback.</summary>
public sealed class SetupTests(OpenPosFixture fixture) : ApiTestBase(fixture)
{
    private static object ValidBusiness(string taxId = "800197268-4") => new
    {
        legal_name = "Tienda de Prueba SAS",
        tax_id = taxId,
        country_code = "CO",
        base_currency = "COP",
        timezone = "America/Bogota",
    };

    private static object Admin(string password = TestPassword) => new { username = "admin", full_name = "Administrador", password };

    private static async Task<JsonNode> ReadAsync(HttpResponseMessage response) => JsonNode.Parse(await response.Content.ReadAsStringAsync())!;

    [Fact]
    public async Task Setup_gate_answers_423_until_the_wizard_runs_and_then_opens()
    {
        Assert.Equal((HttpStatusCode)423, (await Client.GetAsync("/api/v1/users")).StatusCode);

        var status = await ReadAsync(await Client.GetAsync("/api/v1/setup/status"));
        Assert.False(status["setup_completed"]!.GetValue<bool>());
        Assert.True((status["steps_pending"]!.AsArray().Count) > 0);

        var setup = await CompleteSetupAsync();

        Assert.Equal(HttpStatusCode.Unauthorized, (await Client.GetAsync("/api/v1/users")).StatusCode); // no longer locked
        var after = await ReadAsync(await Client.GetAsync("/api/v1/setup/status"));
        Assert.True(after["setup_completed"]!.GetValue<bool>());
        Assert.Empty(after["steps_pending"]!.AsArray());

        // Everything the wizard promises exists.
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM organization.business_settings")));
        Assert.True((await ScalarAsync<bool>("SELECT setup_completed FROM organization.business_settings")));
        Assert.Equal("Caja 1", (await ScalarAsync<string>("SELECT name FROM organization.registers WHERE id = @id", ("id", setup.RegisterId))));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT next_ticket_number FROM organization.registers WHERE id = @id", ("id", setup.RegisterId))));
        Assert.True((await ScalarAsync<bool>("SELECT is_main FROM organization.branches WHERE id = @id", ("id", setup.BranchId))));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM organization.terminals")));
        Assert.Equal("800197268-4", (await ScalarAsync<string>("SELECT tax_id FROM organization.business_settings")));
    }

    [Fact]
    public async Task Setup_can_only_run_once()
    {
        await CompleteSetupAsync();

        var second = await Client.PostAsJsonAsync("/api/v1/setup", new { business = ValidBusiness(), admin = Admin() }, Json);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Equal("SETUP_ALREADY_COMPLETED", (await ReadAsync(second))["code"]!.GetValue<string>());
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM identity.users")));
    }

    [Fact]
    public async Task A_failure_creating_the_administrator_rolls_the_whole_setup_back()
    {
        // The password is in the compromised list, so the Identity contract fails AFTER the business, branch, register and terminal were written.
        var response = await Client.PostAsJsonAsync("/api/v1/setup", new { business = ValidBusiness(), admin = Admin("password123456") }, Json);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("PASSWORD_COMPROMISED", (await ReadAsync(response))["code"]!.GetValue<string>());

        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM organization.business_settings")));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM organization.branches")));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM organization.registers")));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM organization.terminals")));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM identity.users")));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM platform.system_state WHERE key = 'setup_completed'")));
        Assert.Equal((HttpStatusCode)423, (await Client.GetAsync("/api/v1/users")).StatusCode);

        // The wizard can be retried with a good password.
        Assert.Equal(HttpStatusCode.OK, (await Client.PostAsJsonAsync("/api/v1/setup", new { business = ValidBusiness(), admin = Admin() }, Json)).StatusCode);
    }

    [Theory]
    [InlineData("900123456-7")] // wrong check digit
    [InlineData("12345")] // too short
    [InlineData("abc-123")]
    public async Task An_invalid_colombian_NIT_is_422_INVALID_TAX_ID(string taxId)
    {
        var response = await Client.PostAsJsonAsync("/api/v1/setup", new { business = ValidBusiness(taxId), admin = Admin() }, Json);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("INVALID_TAX_ID", (await ReadAsync(response))["code"]!.GetValue<string>());
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM organization.business_settings")));
    }

    [Fact]
    public async Task NIT_formats_are_normalized_and_other_countries_pass_through()
    {
        var response = await Client.PostAsJsonAsync("/api/v1/setup", new { business = ValidBusiness("800.197.268-4"), admin = Admin() }, Json);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("800197268-4", (await ScalarAsync<string>("SELECT tax_id FROM organization.business_settings")));
    }

    [Fact]
    public async Task Other_countries_accept_any_tax_id()
    {
        var business = new { legal_name = "Shop Inc", tax_id = "ANY-TAX-ID", country_code = "US", base_currency = "USD", timezone = "America/New_York" };

        var response = await Client.PostAsJsonAsync("/api/v1/setup", new { business, admin = Admin() }, Json);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("ANY-TAX-ID", (await ScalarAsync<string>("SELECT tax_id FROM organization.business_settings")));
    }

    [Fact]
    public async Task An_unknown_currency_or_timezone_is_rejected()
    {
        var badCurrency = new { legal_name = "x", tax_id = "1", country_code = "US", base_currency = "ZZZ", timezone = "America/New_York" };
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.PostAsJsonAsync("/api/v1/setup", new { business = badCurrency, admin = Admin() }, Json)).StatusCode);

        var badZone = new { legal_name = "x", tax_id = "1", country_code = "US", base_currency = "USD", timezone = "Mars/Olympus" };
        Assert.Equal(HttpStatusCode.BadRequest, (await Client.PostAsJsonAsync("/api/v1/setup", new { business = badZone, admin = Admin() }, Json)).StatusCode);

        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM organization.business_settings")));
    }

    [Fact]
    public async Task Two_concurrent_wizards_create_exactly_one_installation()
    {
        var tasks = Enumerable.Range(0, 3)
            .Select(_ => Client.PostAsJsonAsync("/api/v1/setup", new { business = ValidBusiness(), admin = Admin() }, Json))
            .ToArray();
        var responses = await Task.WhenAll(tasks);

        Assert.Equal(1, responses.Count(httpResponse => httpResponse.StatusCode == HttpStatusCode.OK));
        Assert.Equal(2, responses.Count(httpResponse => httpResponse.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM organization.business_settings")));
    }

    [Fact]
    public async Task Reference_data_is_seeded_the_full_iso_4217_list_and_the_COP_and_USD_denominations()
    {
        Assert.True(((await ScalarAsync<long>("SELECT count(*) FROM organization.currencies"))) > 150);
        Assert.Equal(0, (await ScalarAsync<int>("SELECT minor_units FROM organization.currencies WHERE code = 'COP'")));
        Assert.Equal(2, (await ScalarAsync<int>("SELECT minor_units FROM organization.currencies WHERE code = 'USD'")));
        Assert.Equal(3, (await ScalarAsync<int>("SELECT minor_units FROM organization.currencies WHERE code = 'KWD'")));

        Assert.Equal(6, (await ScalarAsync<long>("SELECT count(*) FROM organization.currency_denominations WHERE currency_code = 'COP' AND kind = 'BILL'")));
        Assert.Equal(5, (await ScalarAsync<long>("SELECT count(*) FROM organization.currency_denominations WHERE currency_code = 'COP' AND kind = 'COIN'")));
        Assert.Equal(7, (await ScalarAsync<long>("SELECT count(*) FROM organization.currency_denominations WHERE currency_code = 'USD' AND kind = 'BILL'")));
        Assert.Equal(6, (await ScalarAsync<long>("SELECT count(*) FROM organization.currency_denominations WHERE currency_code = 'USD' AND kind = 'COIN'")));

        var currencies = await ReadAsync(await Client.GetAsync("/api/v1/setup/currencies"));
        Assert.True((currencies["data"]!.AsArray().Count) > 150);

        var admin = await CreateAdminClientAsync();
        var denominations = await ReadAsync(await admin.GetAsync("/api/v1/currencies/COP/denominations"));
        Assert.Equal("100000.0000", denominations["data"]![0]!["value"]!.GetValue<string>());
        Assert.All(denominations["data"]!.AsArray(), item => Assert.Equal(JsonValueKind.String, item!["value"]!.GetValueKind()));
    }
}
