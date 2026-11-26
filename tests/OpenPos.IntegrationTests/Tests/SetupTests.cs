// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using OpenPos.IntegrationTests.Infrastructure;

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
        (await Client.GetAsync("/api/v1/users")).StatusCode.ShouldBe((HttpStatusCode)423);

        var status = await ReadAsync(await Client.GetAsync("/api/v1/setup/status"));
        status["setup_completed"]!.GetValue<bool>().ShouldBeFalse();
        status["steps_pending"]!.AsArray().Count.ShouldBeGreaterThan(0);

        var setup = await CompleteSetupAsync();

        (await Client.GetAsync("/api/v1/users")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized); // no longer locked
        var after = await ReadAsync(await Client.GetAsync("/api/v1/setup/status"));
        after["setup_completed"]!.GetValue<bool>().ShouldBeTrue();
        after["steps_pending"]!.AsArray().Count.ShouldBe(0);

        // Everything the wizard promises exists.
        (await ScalarAsync<long>("SELECT count(*) FROM organization.business_settings")).ShouldBe(1);
        (await ScalarAsync<bool>("SELECT setup_completed FROM organization.business_settings")).ShouldBeTrue();
        (await ScalarAsync<string>("SELECT name FROM organization.registers WHERE id = @id", ("id", setup.RegisterId))).ShouldBe("Caja 1");
        (await ScalarAsync<long>("SELECT next_ticket_number FROM organization.registers WHERE id = @id", ("id", setup.RegisterId))).ShouldBe(1);
        (await ScalarAsync<bool>("SELECT is_main FROM organization.branches WHERE id = @id", ("id", setup.BranchId))).ShouldBeTrue();
        (await ScalarAsync<long>("SELECT count(*) FROM organization.terminals")).ShouldBe(1);
        (await ScalarAsync<string>("SELECT tax_id FROM organization.business_settings")).ShouldBe("800197268-4");
    }

    [Fact]
    public async Task Setup_can_only_run_once()
    {
        await CompleteSetupAsync();

        var second = await Client.PostAsJsonAsync("/api/v1/setup", new { business = ValidBusiness(), admin = Admin() }, Json);

        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await ReadAsync(second))["code"]!.GetValue<string>().ShouldBe("SETUP_ALREADY_COMPLETED");
        (await ScalarAsync<long>("SELECT count(*) FROM identity.users")).ShouldBe(1);
    }

    [Fact]
    public async Task A_failure_creating_the_administrator_rolls_the_whole_setup_back()
    {
        // The password is in the compromised list, so the Identity contract fails AFTER the business, branch, register and terminal were written.
        var response = await Client.PostAsJsonAsync("/api/v1/setup", new { business = ValidBusiness(), admin = Admin("password123456") }, Json);

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await ReadAsync(response))["code"]!.GetValue<string>().ShouldBe("PASSWORD_COMPROMISED");

        (await ScalarAsync<long>("SELECT count(*) FROM organization.business_settings")).ShouldBe(0);
        (await ScalarAsync<long>("SELECT count(*) FROM organization.branches")).ShouldBe(0);
        (await ScalarAsync<long>("SELECT count(*) FROM organization.registers")).ShouldBe(0);
        (await ScalarAsync<long>("SELECT count(*) FROM organization.terminals")).ShouldBe(0);
        (await ScalarAsync<long>("SELECT count(*) FROM identity.users")).ShouldBe(0);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.system_state WHERE key = 'setup_completed'")).ShouldBe(0);
        (await Client.GetAsync("/api/v1/users")).StatusCode.ShouldBe((HttpStatusCode)423);

        // The wizard can be retried with a good password.
        (await Client.PostAsJsonAsync("/api/v1/setup", new { business = ValidBusiness(), admin = Admin() }, Json)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("900123456-7")] // wrong check digit
    [InlineData("12345")] // too short
    [InlineData("abc-123")]
    public async Task An_invalid_colombian_NIT_is_422_INVALID_TAX_ID(string taxId)
    {
        var response = await Client.PostAsJsonAsync("/api/v1/setup", new { business = ValidBusiness(taxId), admin = Admin() }, Json);

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await ReadAsync(response))["code"]!.GetValue<string>().ShouldBe("INVALID_TAX_ID");
        (await ScalarAsync<long>("SELECT count(*) FROM organization.business_settings")).ShouldBe(0);
    }

    [Fact]
    public async Task NIT_formats_are_normalized_and_other_countries_pass_through()
    {
        var response = await Client.PostAsJsonAsync("/api/v1/setup", new { business = ValidBusiness("800.197.268-4"), admin = Admin() }, Json);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ScalarAsync<string>("SELECT tax_id FROM organization.business_settings")).ShouldBe("800197268-4");
    }

    [Fact]
    public async Task Other_countries_accept_any_tax_id()
    {
        var business = new { legal_name = "Shop Inc", tax_id = "ANY-TAX-ID", country_code = "US", base_currency = "USD", timezone = "America/New_York" };

        var response = await Client.PostAsJsonAsync("/api/v1/setup", new { business, admin = Admin() }, Json);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ScalarAsync<string>("SELECT tax_id FROM organization.business_settings")).ShouldBe("ANY-TAX-ID");
    }

    [Fact]
    public async Task An_unknown_currency_or_timezone_is_rejected()
    {
        var badCurrency = new { legal_name = "x", tax_id = "1", country_code = "US", base_currency = "ZZZ", timezone = "America/New_York" };
        (await Client.PostAsJsonAsync("/api/v1/setup", new { business = badCurrency, admin = Admin() }, Json)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var badZone = new { legal_name = "x", tax_id = "1", country_code = "US", base_currency = "USD", timezone = "Mars/Olympus" };
        (await Client.PostAsJsonAsync("/api/v1/setup", new { business = badZone, admin = Admin() }, Json)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        (await ScalarAsync<long>("SELECT count(*) FROM organization.business_settings")).ShouldBe(0);
    }

    [Fact]
    public async Task Two_concurrent_wizards_create_exactly_one_installation()
    {
        var tasks = Enumerable.Range(0, 3)
            .Select(_ => Client.PostAsJsonAsync("/api/v1/setup", new { business = ValidBusiness(), admin = Admin() }, Json))
            .ToArray();
        var responses = await Task.WhenAll(tasks);

        responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(2);
        (await ScalarAsync<long>("SELECT count(*) FROM organization.business_settings")).ShouldBe(1);
    }

    [Fact]
    public async Task Reference_data_is_seeded_the_full_iso_4217_list_and_the_COP_and_USD_denominations()
    {
        (await ScalarAsync<long>("SELECT count(*) FROM organization.currencies")).ShouldBeGreaterThan(150);
        (await ScalarAsync<int>("SELECT minor_units FROM organization.currencies WHERE code = 'COP'")).ShouldBe(0);
        (await ScalarAsync<int>("SELECT minor_units FROM organization.currencies WHERE code = 'USD'")).ShouldBe(2);
        (await ScalarAsync<int>("SELECT minor_units FROM organization.currencies WHERE code = 'KWD'")).ShouldBe(3);

        (await ScalarAsync<long>("SELECT count(*) FROM organization.currency_denominations WHERE currency_code = 'COP' AND kind = 'BILL'")).ShouldBe(6);
        (await ScalarAsync<long>("SELECT count(*) FROM organization.currency_denominations WHERE currency_code = 'COP' AND kind = 'COIN'")).ShouldBe(5);
        (await ScalarAsync<long>("SELECT count(*) FROM organization.currency_denominations WHERE currency_code = 'USD' AND kind = 'BILL'")).ShouldBe(7);
        (await ScalarAsync<long>("SELECT count(*) FROM organization.currency_denominations WHERE currency_code = 'USD' AND kind = 'COIN'")).ShouldBe(6);

        var currencies = await ReadAsync(await Client.GetAsync("/api/v1/setup/currencies"));
        currencies["data"]!.AsArray().Count.ShouldBeGreaterThan(150);

        var admin = await CreateAdminClientAsync();
        var denominations = await ReadAsync(await admin.GetAsync("/api/v1/currencies/COP/denominations"));
        denominations["data"]![0]!["value"]!.GetValue<decimal>().ShouldBe(100000m);
    }
}
