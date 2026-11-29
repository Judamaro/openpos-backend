// SPDX-License-Identifier: AGPL-3.0-or-later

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
        Assert.Single(branches["data"]!.AsArray());
        Assert.True(branches["data"]![0]!["is_main"]!.GetValue<bool>());

        var register = await ReadAsync(await admin.GetAsync($"/api/v1/registers/{setup.RegisterId}"));
        Assert.Equal("Caja 1", register["name"]!.GetValue<string>());
        Assert.Equal("A-", register["ticket_prefix"]!.GetValue<string>());
        Assert.Equal(1, register["next_ticket_number"]!.GetValue<long>());

        var terminals = await ReadAsync(await admin.GetAsync($"/api/v1/terminals?register_id={setup.RegisterId}"));
        Assert.Single(terminals["data"]!.AsArray());
        Assert.False(terminals["data"]![0]!.AsObject().ContainsKey("device_token_hash"));
        Assert.False(terminals["data"]![0]!.AsObject().ContainsKey("device_token"));
    }

    [Fact]
    public async Task Pairing_codes_are_8_chars_expire_in_10_minutes_are_stored_hashed_and_single_use()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();

        var created = await ReadAsync(await admin.PostAsync($"/api/v1/registers/{setup.RegisterId}/pairing-codes", null));
        var code = created["code"]!.GetValue<string>();
        Assert.Equal(8, code.Length);
        var expires = created["expires_at"]!.GetValue<DateTimeOffset>();
        Assert.InRange((expires - DateTimeOffset.UtcNow), TimeSpan.FromMinutes(9), TimeSpan.FromMinutes(10.1));

        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM organization.terminal_pairing_codes WHERE code_hash = @c", ("c", code)))); // plain code is not stored
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM organization.terminal_pairing_codes")));

        var pair = await Client.PostAsJsonAsync("/api/v1/terminals/pair", new { code = code.ToLowerInvariant(), name = "Tablet 2", platform = "android" }, Json);
        Assert.Equal(HttpStatusCode.OK, pair.StatusCode);
        var body = await ReadAsync(pair);
        var deviceToken = body["device_token"]!.GetValue<string>();
        Assert.True(deviceToken.Length >= 43); // 256 bits, base64url
        var terminalId = body["terminal_id"]!.GetValue<Guid>();

        // Only a hash is stored.
        Assert.NotEqual(deviceToken, (await ScalarAsync<string>("SELECT device_token_hash FROM organization.terminals WHERE id = @id", ("id", terminalId))));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM organization.terminals WHERE device_token_hash = @t", ("t", deviceToken))));

        // Second use of the same code: PAIRING_CODE_INVALID.
        var again = await Client.PostAsJsonAsync("/api/v1/terminals/pair", new { code, name = "Otra", platform = "ios" }, Json);
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
        Assert.Equal("PAIRING_CODE_INVALID", (await CodeOf(again)));

        // Event and audit entry.
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'terminal.paired'")));
        Assert.True(((await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'terminal.paired'"))) >= 1);
    }

    [Fact]
    public async Task Unknown_and_expired_pairing_codes_are_PAIRING_CODE_INVALID()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();

        var unknown = await Client.PostAsJsonAsync("/api/v1/terminals/pair", new { code = "ZZZZ2222", name = "x" }, Json);
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Equal("PAIRING_CODE_INVALID", (await CodeOf(unknown)));

        var code = (await ReadAsync(await admin.PostAsync($"/api/v1/registers/{setup.RegisterId}/pairing-codes", null)))["code"]!.GetValue<string>();
        await ExecuteSqlAsync("UPDATE organization.terminal_pairing_codes SET expires_at = now() - interval '1 minute'");
        var expired = await Client.PostAsJsonAsync("/api/v1/terminals/pair", new { code, name = "x" }, Json);
        Assert.Equal(HttpStatusCode.BadRequest, expired.StatusCode);
        Assert.Equal("PAIRING_CODE_INVALID", (await CodeOf(expired)));
    }

    [Fact]
    public async Task The_same_pairing_code_used_concurrently_pairs_exactly_one_terminal()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var code = (await ReadAsync(await admin.PostAsync($"/api/v1/registers/{setup.RegisterId}/pairing-codes", null)))["code"]!.GetValue<string>();

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(index => Client.PostAsJsonAsync("/api/v1/terminals/pair", new { code, name = $"T{index}" }, Json)));

        Assert.Equal(1, responses.Count(httpResponse => httpResponse.StatusCode == HttpStatusCode.OK));
        Assert.Equal(2, (await ScalarAsync<long>("SELECT count(*) FROM organization.terminals"))); // the default one + the winner
    }

    [Fact]
    public async Task Pairing_codes_need_the_branches_permission()
    {
        var setup = await CompleteSetupAsync();
        var cashier = await CreateCashierClientAsync();

        var response = await cashier.Client.PostAsync($"/api/v1/registers/{setup.RegisterId}/pairing-codes", null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("settings.branches.manage", (await ReadAsync(response))["detail"]!.GetValue<string>());
    }

    [Fact]
    public async Task Heartbeat_records_the_last_seen_time_and_needs_a_valid_device_token()
    {
        var setup = await CompleteSetupAsync();

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/terminals/current/heartbeat") { Content = JsonContent.Create(new { app_version = "1.2.3" }, options: Json) };
        request.Headers.Add("X-Device-Token", setup.DeviceToken);
        var ok = await Client.SendAsync(request);

        Assert.True(HttpStatusCode.OK == ok.StatusCode, await ok.Content.ReadAsStringAsync());
        Assert.Equal(setup.TerminalId, (await ReadAsync(ok))["terminal_id"]!.GetValue<Guid>());
        Assert.Equal("1.2.3", (await ScalarAsync<string>("SELECT app_version FROM organization.terminals WHERE id = @id", ("id", setup.TerminalId))));

        Assert.Equal(HttpStatusCode.Unauthorized, (await Client.PostAsync("/api/v1/terminals/current/heartbeat", null)).StatusCode);
        using var wrong = new HttpRequestMessage(HttpMethod.Post, "/api/v1/terminals/current/heartbeat");
        wrong.Headers.Add("X-Device-Token", "not-a-token");
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client.SendAsync(wrong)).StatusCode);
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
        Assert.Equal(HttpStatusCode.OK, (await Client.SendAsync(heartbeat())).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cashier.Client.GetAsync("/api/v1/me/permissions")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client.GetAsync("/api/v1/terminals/current/cashiers")).StatusCode);

        var revoke = await admin.PostAsync($"/api/v1/terminals/{cashier.TerminalId}/revoke", null);
        Assert.True(HttpStatusCode.OK == revoke.StatusCode, await revoke.Content.ReadAsStringAsync());
        Assert.Equal("REVOKED", (await ReadAsync(revoke))["status"]!.GetValue<string>());

        // After: the next request with that device token is 401, PIN login is refused, and the terminal's session is dead.
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client.SendAsync(heartbeat())).StatusCode);
        using var cashiers = new HttpRequestMessage(HttpMethod.Get, "/api/v1/terminals/current/cashiers");
        cashiers.Headers.Add("X-Device-Token", cashier.DeviceToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client.SendAsync(cashiers)).StatusCode);

        using var pin = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/pin-login") { Content = JsonContent.Create(new { username = cashier.User.Username, pin = cashier.User.Pin }, options: Json) };
        pin.Headers.Add("X-Device-Token", cashier.DeviceToken);
        var pinResponse = await Client.SendAsync(pin);
        Assert.Equal(HttpStatusCode.Unauthorized, pinResponse.StatusCode);
        Assert.Equal("PIN_NOT_ALLOWED_ON_DEVICE", (await CodeOf(pinResponse)));

        Assert.Equal(HttpStatusCode.Unauthorized, (await cashier.Client.GetAsync("/api/v1/me/permissions")).StatusCode);
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM identity.auth_sessions WHERE terminal_id = @t AND revoked_at IS NULL", ("t", cashier.TerminalId))));

        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'terminal.revoked'")));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'terminal.revoked'")));

        // Other terminals are not affected.
        using var other = new HttpRequestMessage(HttpMethod.Post, "/api/v1/terminals/current/heartbeat");
        other.Headers.Add("X-Device-Token", setup.DeviceToken);
        Assert.Equal(HttpStatusCode.OK, (await Client.SendAsync(other)).StatusCode);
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

        Assert.Equal(Enumerable.Range(1, 50).Select(index => (long)index), numbers.Select(number => number.Number).Order());
        Assert.Equal(50, numbers.Select(number => number.Formatted).Distinct().Count());
        Assert.Equal("A-00000001", numbers.Min(number => number.Formatted));
        Assert.Equal("A-00000050", numbers.Max(number => number.Formatted));
        Assert.Equal(51, (await ScalarAsync<long>("SELECT next_ticket_number FROM organization.registers WHERE id = @id", ("id", setup.RegisterId))));
    }

    [Fact]
    public async Task A_rolled_back_sale_does_not_consume_its_number()
    {
        var setup = await CompleteSetupAsync();

        await WithScopeAsync(async sp =>
        {
            await using var tx = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            Assert.Equal(1, (await sp.GetRequiredService<ITicketNumberAllocator>().AllocateAsync(setup.RegisterId)).Number);
            await tx.RollbackAsync();
        });

        var next = await WithScopeAsync(async sp =>
        {
            await using var tx = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            var number = await sp.GetRequiredService<ITicketNumberAllocator>().AllocateAsync(setup.RegisterId);
            await tx.CommitAsync();
            return number;
        });
        Assert.Equal(1, next.Number);
    }

    [Fact]
    public async Task Allocating_outside_a_transaction_is_refused()
    {
        var setup = await CompleteSetupAsync();

        await WithScopeAsync(async sp =>
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => sp.GetRequiredService<ITicketNumberAllocator>().AllocateAsync(setup.RegisterId));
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
            Assert.NotNull(info);
            Assert.Equal(setup.TerminalId, info.TerminalId);
            Assert.Equal(setup.RegisterId, info.RegisterId);
            Assert.Equal(setup.BranchId, info.BranchId);
            Assert.True(info.IsActive);
            Assert.Null((await terminals.ResolveByDeviceTokenAsync("nope")));

            var branches = sp.GetRequiredService<IBranchDirectory>();
            Assert.Equal(setup.BranchId, (await branches.GetMainAsync())!.Id);
            Assert.Equal("A-", (await branches.GetRegisterAsync(setup.RegisterId))!.TicketPrefix);
            Assert.Equal(0, (await sp.GetRequiredService<ICurrencyCatalog>().FindAsync("COP"))!.MinorUnits);
        });
    }
}
