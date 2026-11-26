// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.IntegrationTests.Infrastructure;
using OpenPos.Modules.Organization.Contracts;

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CFG-04 (MVP): branches, registers, terminals, pairing, revocation, heartbeat and the gap-free ticket numbering.</summary>
public sealed class TerminalAndNumberingTests(OpenPosFixture fixture) : ApiTestBase(fixture)
{
    private static async Task<JsonNode> ReadAsync(HttpResponseMessage response) => JsonNode.Parse(await response.Content.ReadAsStringAsync())!;

    private static async Task<string> CodeOf(HttpResponseMessage response) => (await ReadAsync(response))["code"]!.GetValue<string>();

    [Fact]
    public async Task Admin_reads_branches_registers_and_terminals()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();

        var branches = await ReadAsync(await admin.GetAsync("/api/v1/branches"));
        branches["data"]!.AsArray().Count.ShouldBe(1);
        branches["data"]![0]!["is_main"]!.GetValue<bool>().ShouldBeTrue();

        var register = await ReadAsync(await admin.GetAsync($"/api/v1/registers/{setup.RegisterId}"));
        register["name"]!.GetValue<string>().ShouldBe("Caja 1");
        register["ticket_prefix"]!.GetValue<string>().ShouldBe("A-");
        register["next_ticket_number"]!.GetValue<long>().ShouldBe(1);

        var terminals = await ReadAsync(await admin.GetAsync($"/api/v1/terminals?register_id={setup.RegisterId}"));
        terminals["data"]!.AsArray().Count.ShouldBe(1);
        terminals["data"]![0]!.AsObject().ContainsKey("device_token_hash").ShouldBeFalse();
        terminals["data"]![0]!.AsObject().ContainsKey("device_token").ShouldBeFalse();
    }

    [Fact]
    public async Task Pairing_codes_are_8_chars_expire_in_10_minutes_are_stored_hashed_and_single_use()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();

        var created = await ReadAsync(await admin.PostAsync($"/api/v1/registers/{setup.RegisterId}/pairing-codes", null));
        var code = created["code"]!.GetValue<string>();
        code.Length.ShouldBe(8);
        var expires = created["expires_at"]!.GetValue<DateTimeOffset>();
        (expires - DateTimeOffset.UtcNow).ShouldBeInRange(TimeSpan.FromMinutes(9), TimeSpan.FromMinutes(10.1));

        (await ScalarAsync<long>("SELECT count(*) FROM organization.terminal_pairing_codes WHERE code_hash = @c", ("c", code))).ShouldBe(0); // plain code is not stored
        (await ScalarAsync<long>("SELECT count(*) FROM organization.terminal_pairing_codes")).ShouldBe(1);

        var pair = await Client.PostAsJsonAsync("/api/v1/terminals/pair", new { code = code.ToLowerInvariant(), name = "Tablet 2", platform = "android" }, Json);
        pair.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await ReadAsync(pair);
        var deviceToken = body["device_token"]!.GetValue<string>();
        deviceToken.Length.ShouldBeGreaterThanOrEqualTo(43); // 256 bits, base64url
        var terminalId = body["terminal_id"]!.GetValue<Guid>();

        // Only a hash is stored.
        (await ScalarAsync<string>("SELECT device_token_hash FROM organization.terminals WHERE id = @id", ("id", terminalId))).ShouldNotBe(deviceToken);
        (await ScalarAsync<long>("SELECT count(*) FROM organization.terminals WHERE device_token_hash = @t", ("t", deviceToken))).ShouldBe(0);

        // Second use of the same code: PAIRING_CODE_INVALID.
        var again = await Client.PostAsJsonAsync("/api/v1/terminals/pair", new { code, name = "Otra", platform = "ios" }, Json);
        again.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(again)).ShouldBe("PAIRING_CODE_INVALID");

        // Event and audit entry.
        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'terminal.paired'")).ShouldBe(1);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'terminal.paired'")).ShouldBeGreaterThanOrEqualTo(1);
    }

    [Fact]
    public async Task Unknown_and_expired_pairing_codes_are_PAIRING_CODE_INVALID()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();

        var unknown = await Client.PostAsJsonAsync("/api/v1/terminals/pair", new { code = "ZZZZ2222", name = "x" }, Json);
        unknown.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(unknown)).ShouldBe("PAIRING_CODE_INVALID");

        var code = (await ReadAsync(await admin.PostAsync($"/api/v1/registers/{setup.RegisterId}/pairing-codes", null)))["code"]!.GetValue<string>();
        await ExecuteSqlAsync("UPDATE organization.terminal_pairing_codes SET expires_at = now() - interval '1 minute'");
        var expired = await Client.PostAsJsonAsync("/api/v1/terminals/pair", new { code, name = "x" }, Json);
        expired.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOf(expired)).ShouldBe("PAIRING_CODE_INVALID");
    }

    [Fact]
    public async Task The_same_pairing_code_used_concurrently_pairs_exactly_one_terminal()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var code = (await ReadAsync(await admin.PostAsync($"/api/v1/registers/{setup.RegisterId}/pairing-codes", null)))["code"]!.GetValue<string>();

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(i => Client.PostAsJsonAsync("/api/v1/terminals/pair", new { code, name = $"T{i}" }, Json)));

        responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        (await ScalarAsync<long>("SELECT count(*) FROM organization.terminals")).ShouldBe(2); // the default one + the winner
    }

    [Fact]
    public async Task Pairing_codes_need_the_branches_permission()
    {
        var setup = await CompleteSetupAsync();
        var cashier = await CreateCashierClientAsync();

        var response = await cashier.Client.PostAsync($"/api/v1/registers/{setup.RegisterId}/pairing-codes", null);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ReadAsync(response))["detail"]!.GetValue<string>().ShouldBe("settings.branches.manage");
    }

    [Fact]
    public async Task Heartbeat_records_the_last_seen_time_and_needs_a_valid_device_token()
    {
        var setup = await CompleteSetupAsync();

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/terminals/current/heartbeat") { Content = JsonContent.Create(new { app_version = "1.2.3" }, options: Json) };
        request.Headers.Add("X-Device-Token", setup.DeviceToken);
        var ok = await Client.SendAsync(request);

        ok.StatusCode.ShouldBe(HttpStatusCode.OK, await ok.Content.ReadAsStringAsync());
        (await ReadAsync(ok))["terminal_id"]!.GetValue<Guid>().ShouldBe(setup.TerminalId);
        (await ScalarAsync<string>("SELECT app_version FROM organization.terminals WHERE id = @id", ("id", setup.TerminalId))).ShouldBe("1.2.3");

        (await Client.PostAsync("/api/v1/terminals/current/heartbeat", null)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var wrong = new HttpRequestMessage(HttpMethod.Post, "/api/v1/terminals/current/heartbeat");
        wrong.Headers.Add("X-Device-Token", "not-a-token");
        (await Client.SendAsync(wrong)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Revoking_a_terminal_kills_its_device_token_and_its_sessions()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var cashier = await CreateCashierClientAsync();

        // Before: the device token works and the cashier's session works.
        Func<HttpRequestMessage> heartbeat = () =>
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/terminals/current/heartbeat");
            request.Headers.Add("X-Device-Token", cashier.DeviceToken);
            return request;
        };
        (await Client.SendAsync(heartbeat())).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await cashier.Client.GetAsync("/api/v1/me/permissions")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await Client.GetAsync("/api/v1/terminals/current/cashiers")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var revoke = await admin.PostAsync($"/api/v1/terminals/{cashier.TerminalId}/revoke", null);
        revoke.StatusCode.ShouldBe(HttpStatusCode.OK, await revoke.Content.ReadAsStringAsync());
        (await ReadAsync(revoke))["status"]!.GetValue<string>().ShouldBe("REVOKED");

        // After: the next request with that device token is 401, PIN login is refused, and the terminal's session is dead.
        (await Client.SendAsync(heartbeat())).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var cashiers = new HttpRequestMessage(HttpMethod.Get, "/api/v1/terminals/current/cashiers");
        cashiers.Headers.Add("X-Device-Token", cashier.DeviceToken);
        (await Client.SendAsync(cashiers)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var pin = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/pin-login") { Content = JsonContent.Create(new { username = cashier.User.Username, pin = cashier.User.Pin }, options: Json) };
        pin.Headers.Add("X-Device-Token", cashier.DeviceToken);
        var pinResponse = await Client.SendAsync(pin);
        pinResponse.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CodeOf(pinResponse)).ShouldBe("PIN_NOT_ALLOWED_ON_DEVICE");

        (await cashier.Client.GetAsync("/api/v1/me/permissions")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await ScalarAsync<long>("SELECT count(*) FROM identity.auth_sessions WHERE terminal_id = @t AND revoked_at IS NULL", ("t", cashier.TerminalId))).ShouldBe(0);

        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'terminal.revoked'")).ShouldBe(1);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'terminal.revoked'")).ShouldBe(1);

        // Other terminals are not affected.
        using var other = new HttpRequestMessage(HttpMethod.Post, "/api/v1/terminals/current/heartbeat");
        other.Headers.Add("X-Device-Token", setup.DeviceToken);
        (await Client.SendAsync(other)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // ----- ticket numbering ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task Fifty_parallel_allocations_on_one_register_give_fifty_consecutive_numbers_without_gaps()
    {
        var setup = await CompleteSetupAsync();

        var numbers = await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => Task.Run(() => WithScopeAsync(async sp =>
        {
            // Like a sale: allocate inside the transaction that completes it.
            await using var tx = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            var number = await sp.GetRequiredService<ITicketNumberAllocator>().AllocateAsync(setup.RegisterId);
            await tx.CommitAsync();
            return number;
        }))));

        numbers.Select(n => n.Number).Order().ShouldBe(Enumerable.Range(1, 50).Select(i => (long)i));
        numbers.Select(n => n.Formatted).Distinct().Count().ShouldBe(50);
        numbers.Min(n => n.Formatted).ShouldBe("A-00000001");
        numbers.Max(n => n.Formatted).ShouldBe("A-00000050");
        (await ScalarAsync<long>("SELECT next_ticket_number FROM organization.registers WHERE id = @id", ("id", setup.RegisterId))).ShouldBe(51);
    }

    [Fact]
    public async Task A_rolled_back_sale_does_not_consume_its_number()
    {
        var setup = await CompleteSetupAsync();

        await WithScopeAsync(async sp =>
        {
            await using var tx = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            (await sp.GetRequiredService<ITicketNumberAllocator>().AllocateAsync(setup.RegisterId)).Number.ShouldBe(1);
            await tx.RollbackAsync();
        });

        var next = await WithScopeAsync(async sp =>
        {
            await using var tx = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            var number = await sp.GetRequiredService<ITicketNumberAllocator>().AllocateAsync(setup.RegisterId);
            await tx.CommitAsync();
            return number;
        });
        next.Number.ShouldBe(1);
    }

    [Fact]
    public async Task Allocating_outside_a_transaction_is_refused()
    {
        var setup = await CompleteSetupAsync();

        await WithScopeAsync(async sp =>
        {
            await Should.ThrowAsync<InvalidOperationException>(() => sp.GetRequiredService<ITicketNumberAllocator>().AllocateAsync(setup.RegisterId));
        });
    }

    [Fact]
    public async Task The_directories_resolve_terminals_branches_and_registers()
    {
        var setup = await CompleteSetupAsync();

        await WithScopeAsync(async sp =>
        {
            var terminals = sp.GetRequiredService<ITerminalDirectory>();
            var info = await terminals.ResolveByDeviceTokenAsync(setup.DeviceToken);
            info.ShouldNotBeNull();
            info.TerminalId.ShouldBe(setup.TerminalId);
            info.RegisterId.ShouldBe(setup.RegisterId);
            info.BranchId.ShouldBe(setup.BranchId);
            info.IsActive.ShouldBeTrue();
            (await terminals.ResolveByDeviceTokenAsync("nope")).ShouldBeNull();

            var branches = sp.GetRequiredService<IBranchDirectory>();
            (await branches.GetMainAsync())!.Id.ShouldBe(setup.BranchId);
            (await branches.GetRegisterAsync(setup.RegisterId))!.TicketPrefix.ShouldBe("A-");
            (await sp.GetRequiredService<ICurrencyCatalog>().FindAsync("COP"))!.MinorUnits.ShouldBe(0);
        });
    }
}
