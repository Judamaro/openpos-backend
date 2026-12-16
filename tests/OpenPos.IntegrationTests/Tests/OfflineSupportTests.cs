// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>OFF-01: the light health probe, the heartbeat report, the ticket number blocks, the signed offline bundle, the Sync settings and the catalog version.</summary>
public sealed class OfflineSupportTests(OpenPosFixture fixture) : ApiTestBase(fixture)
{
    private const string DeviceTokenHeader = "X-Device-Token";

    private static async Task<JsonNode> ReadAsync(HttpResponseMessage response) => JsonNode.Parse(await response.Content.ReadAsStringAsync())!;

    private static async Task<string> CodeOf(HttpResponseMessage response) => (await ReadAsync(response))["code"]!.GetValue<string>();

    private Task<HttpResponseMessage> DeviceAsync(HttpMethod method, string url, string? token, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (token is not null)
        {
            request.Headers.Add(DeviceTokenHeader, token);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: Json);
        }

        return Client.SendAsync(request);
    }

    private async Task<JsonNode> ReserveAsync(string token)
    {
        var response = await DeviceAsync(HttpMethod.Post, "/api/v1/terminals/current/ticket-blocks", token);
        Assert.True(HttpStatusCode.Created == response.StatusCode, await response.Content.ReadAsStringAsync());
        return await ReadAsync(response);
    }

    private static Task<HttpResponseMessage> WithIfMatchAsync(HttpClient client, HttpMethod method, string url, string? ifMatch, object? body = null)
    {
        var request = new HttpRequestMessage(method, url) { Content = JsonContent.Create(body ?? new { }, options: Json) };
        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return client.SendAsync(request);
    }

    // ----- health (RN-1) ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Health_AnswersAnonymouslyBeforeSetup_WithStatusAndServerTime()
    {
        var response = await Client.GetAsync("/api/v1/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await ReadAsync(response);
        Assert.Equal("ok", body["status"]!.GetValue<string>());
        Assert.InRange(Math.Abs((body["server_time"]!.GetValue<DateTimeOffset>() - DateTimeOffset.UtcNow).TotalSeconds), 0, 30);
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync("/health/live")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync("/health/ready")).StatusCode);
    }

    [Fact]
    public async Task Health_StillAnswersDuringMaintenanceMode_WhileOtherRoutesAre503()
    {
        await CompleteSetupAsync();
        var maintenance = Services.GetRequiredService<IMaintenanceSwitch>();
        await maintenance.SetAsync(true, CancellationToken.None);
        try
        {
            Assert.Equal(HttpStatusCode.OK, (await Client.GetAsync("/api/v1/health")).StatusCode);
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await Client.GetAsync("/api/v1/sync/bundle-key")).StatusCode);
        }
        finally
        {
            await maintenance.SetAsync(false, CancellationToken.None);
        }
    }

    [Fact]
    public void Health_IsNotRateLimited_ButOtherPublicRoutesAre()
    {
        var endpoints = Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();

        var health = endpoints.Single(endpoint => endpoint.RoutePattern.RawText == "/api/v1/health");
        var version = endpoints.Single(endpoint => endpoint.RoutePattern.RawText == "/api/v1/system/version");

        Assert.Null(health.Metadata.GetMetadata<Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute>());
        Assert.NotNull(version.Metadata.GetMetadata<Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute>());
    }

    // ----- heartbeat (RN-2) ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Heartbeat_StoresTheClockSkewAndThePendingQueue_AndAnswersTheSkew()
    {
        var setup = await CompleteSetupAsync();
        var oldest = DateTimeOffset.UtcNow.AddMinutes(-20);

        var response = await DeviceAsync(
            HttpMethod.Post,
            "/api/v1/terminals/current/heartbeat",
            setup.DeviceToken,
            new { app_version = "1.0.0", client_time = DateTimeOffset.UtcNow.AddSeconds(90), pending_operations = 7, oldest_pending_at = oldest });

        Assert.True(HttpStatusCode.OK == response.StatusCode, await response.Content.ReadAsStringAsync());
        var skew = (await ReadAsync(response))["clock_skew_ms"]!.GetValue<long>();
        Assert.InRange(skew, 85_000, 95_000);
        Assert.Equal(skew, await ScalarAsync<long>("SELECT clock_skew_ms FROM organization.terminals WHERE id = @id", ("id", setup.TerminalId)));
        Assert.Equal(7, await ScalarAsync<int>("SELECT pending_operations FROM organization.terminals WHERE id = @id", ("id", setup.TerminalId)));
        Assert.InRange(Math.Abs((await ScalarAsync<DateTime>("SELECT oldest_pending_at FROM organization.terminals WHERE id = @id", ("id", setup.TerminalId)) - oldest).TotalSeconds), 0, 1);
    }

    [Fact]
    public async Task Heartbeat_WithoutClientTime_KeepsTheStoredSkew_AndZeroPendingClearsTheQueue()
    {
        var setup = await CompleteSetupAsync();
        await DeviceAsync(HttpMethod.Post, "/api/v1/terminals/current/heartbeat", setup.DeviceToken, new { client_time = DateTimeOffset.UtcNow.AddSeconds(-30), pending_operations = 2, oldest_pending_at = DateTimeOffset.UtcNow.AddMinutes(-5) });
        var stored = await ScalarAsync<long>("SELECT clock_skew_ms FROM organization.terminals WHERE id = @id", ("id", setup.TerminalId));

        var response = await DeviceAsync(HttpMethod.Post, "/api/v1/terminals/current/heartbeat", setup.DeviceToken, new { pending_operations = 0 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(stored, (await ReadAsync(response))["clock_skew_ms"]!.GetValue<long>());
        Assert.InRange(stored, -35_000, -25_000);
        Assert.Equal(stored, await ScalarAsync<long>("SELECT clock_skew_ms FROM organization.terminals WHERE id = @id", ("id", setup.TerminalId)));
        Assert.Equal(0, await ScalarAsync<int>("SELECT pending_operations FROM organization.terminals WHERE id = @id", ("id", setup.TerminalId)));
        Assert.Null(await ScalarAsync<DateTime?>("SELECT oldest_pending_at FROM organization.terminals WHERE id = @id", ("id", setup.TerminalId)));
    }

    [Fact]
    public async Task Heartbeat_WithoutTheReport_AnswersANullSkew_AndANegativeQueueIsRejected()
    {
        var setup = await CompleteSetupAsync();

        var plain = await DeviceAsync(HttpMethod.Post, "/api/v1/terminals/current/heartbeat", setup.DeviceToken);
        var negative = await DeviceAsync(HttpMethod.Post, "/api/v1/terminals/current/heartbeat", setup.DeviceToken, new { pending_operations = -1 });

        Assert.Equal(HttpStatusCode.OK, plain.StatusCode);
        Assert.Null((await ReadAsync(plain))["clock_skew_ms"]);
        Assert.Equal(HttpStatusCode.BadRequest, negative.StatusCode);
        Assert.Equal("VALIDATION_FAILED", await CodeOf(negative));
    }

    // ----- ticket blocks (RN-3) --------------------------------------------------------------------------------------------

    [Fact]
    public async Task TicketBlock_ReservesConsecutiveRanges_AdvancesTheRegisterCounter_AndTheThirdIsRefused()
    {
        var setup = await CompleteSetupAsync();

        var first = await ReserveAsync(setup.DeviceToken);
        var second = await ReserveAsync(setup.DeviceToken);
        var third = await DeviceAsync(HttpMethod.Post, "/api/v1/terminals/current/ticket-blocks", setup.DeviceToken);

        Assert.Equal(1, first["range_from"]!.GetValue<long>());
        Assert.Equal(200, first["range_to"]!.GetValue<long>());
        Assert.Equal(201, second["range_from"]!.GetValue<long>());
        Assert.Equal(400, second["range_to"]!.GetValue<long>());
        Assert.Equal("A-", first["prefix"]!.GetValue<string>());
        Assert.NotEqual(first["id"]!.GetValue<Guid>(), second["id"]!.GetValue<Guid>());
        Assert.Equal(HttpStatusCode.Conflict, third.StatusCode);
        Assert.Equal("TICKET_BLOCK_LIMIT", await CodeOf(third));
        Assert.Equal(401, await ScalarAsync<long>("SELECT next_ticket_number FROM organization.registers WHERE id = @id", ("id", setup.RegisterId)));
        Assert.Equal(2, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'sync.ticket_block.issued'"));
    }

    [Fact]
    public async Task TicketBlock_OnlineSaleNumbersContinueAfterTheBlock()
    {
        var setup = await CompleteSetupAsync();
        await ReserveAsync(setup.DeviceToken);

        var number = await WithScopeAsync(async sp =>
        {
            await using var tx = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            var allocated = await sp.GetRequiredService<ITicketNumberAllocator>().AllocateAsync(setup.RegisterId);
            await tx.CommitAsync();
            return allocated;
        });

        Assert.Equal(201, number.Number);
        Assert.Equal("A-00000201", number.Formatted);
    }

    [Fact]
    public async Task TicketBlock_AUsedUpBlockFreesTheSlot()
    {
        var setup = await CompleteSetupAsync();
        await ReserveAsync(setup.DeviceToken);
        await ReserveAsync(setup.DeviceToken);
        await ExecuteSqlAsync("UPDATE organization.ticket_number_blocks SET exhausted_at = now() WHERE range_from = 1");

        var third = await ReserveAsync(setup.DeviceToken);

        Assert.Equal(401, third["range_from"]!.GetValue<long>());
    }

    [Fact]
    public async Task TicketBlock_UsesTheConfiguredSize_AndNeedsAValidDeviceToken()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var settings = await WithIfMatchAsync(admin, HttpMethod.Patch, "/api/v1/settings/sync", "\"0\"", new { ticket_block_size = 25 });
        Assert.True(HttpStatusCode.OK == settings.StatusCode, await settings.Content.ReadAsStringAsync());

        var block = await ReserveAsync(setup.DeviceToken);

        Assert.Equal(1, block["range_from"]!.GetValue<long>());
        Assert.Equal(25, block["range_to"]!.GetValue<long>());
        Assert.Equal(HttpStatusCode.Unauthorized, (await DeviceAsync(HttpMethod.Post, "/api/v1/terminals/current/ticket-blocks", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await DeviceAsync(HttpMethod.Post, "/api/v1/terminals/current/ticket-blocks", "not-a-token")).StatusCode);
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM organization.ticket_number_blocks"));
    }

    [Fact]
    public async Task TicketBlock_RevokingTheTerminalClosesItsBlocks_AndKeepsTheOnesOfOtherTerminals()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var (otherId, otherToken) = await PairTerminalAsync(admin, setup.RegisterId);
        await ReserveAsync(setup.DeviceToken);
        await ReserveAsync(otherToken);

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/v1/terminals/{otherId}/revoke", null)).StatusCode);

        Assert.NotNull(await ScalarAsync<DateTime?>("SELECT closed_at FROM organization.ticket_number_blocks WHERE terminal_id = @id", ("id", otherId)));
        Assert.Null(await ScalarAsync<DateTime?>("SELECT closed_at FROM organization.ticket_number_blocks WHERE terminal_id = @id", ("id", setup.TerminalId)));
        Assert.Equal(HttpStatusCode.Unauthorized, (await DeviceAsync(HttpMethod.Post, "/api/v1/terminals/current/ticket-blocks", otherToken)).StatusCode);
    }

    [Fact]
    public async Task TicketBlock_DeactivatingTheRegisterClosesItsBlocks()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var created = await admin.PostAsJsonAsync("/api/v1/registers", new { branch_id = setup.BranchId, code = "c2", name = "Caja 2", ticket_prefix = "B-" }, Json);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var register = await ReadAsync(created);
        var registerId = register["id"]!.GetValue<Guid>();
        var (_, token) = await PairTerminalAsync(admin, registerId);
        var block = await ReserveAsync(token);
        Assert.Equal("B-", block["prefix"]!.GetValue<string>());

        var deactivate = await WithIfMatchAsync(admin, HttpMethod.Post, $"/api/v1/registers/{registerId}/deactivate", $"\"{register["version"]!.GetValue<int>()}\"");

        Assert.True(HttpStatusCode.OK == deactivate.StatusCode, await deactivate.Content.ReadAsStringAsync());
        Assert.NotNull(await ScalarAsync<DateTime?>("SELECT closed_at FROM organization.ticket_number_blocks WHERE register_id = @id", ("id", registerId)));
    }

    [Fact]
    public async Task TicketBlock_ConcurrentReservationsOfTwoTerminalsOfTheSameRegister_NeverOverlap()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var (_, otherToken) = await PairTerminalAsync(admin, setup.RegisterId);
        var tokens = new[] { setup.DeviceToken, otherToken, setup.DeviceToken, otherToken };

        var blocks = await Task.WhenAll(tokens.Select(token => Task.Run(() => ReserveAsync(token))));

        var ranges = blocks.Select(block => (From: block["range_from"]!.GetValue<long>(), To: block["range_to"]!.GetValue<long>())).OrderBy(range => range.From).ToList();
        Assert.Equal([1L, 201L, 401L, 601L], ranges.Select(range => range.From));
        Assert.Equal([200L, 400L, 600L, 800L], ranges.Select(range => range.To));
        Assert.Equal(801, await ScalarAsync<long>("SELECT next_ticket_number FROM organization.registers WHERE id = @id", ("id", setup.RegisterId)));
    }

    // ----- offline bundle (RN-4) -------------------------------------------------------------------------------------------

    private async Task<(string PublicKey, JsonNode Body)> FetchBundleAsync(string token)
    {
        var keyResponse = await Client.GetAsync("/api/v1/sync/bundle-key");
        Assert.True(HttpStatusCode.OK == keyResponse.StatusCode, await keyResponse.Content.ReadAsStringAsync());
        var response = await DeviceAsync(HttpMethod.Get, "/api/v1/terminals/current/offline-bundle", token);
        Assert.True(HttpStatusCode.OK == response.StatusCode, await response.Content.ReadAsStringAsync());
        return ((await ReadAsync(keyResponse))["public_key"]!.GetValue<string>(), await ReadAsync(response));
    }

    private static bool VerifiesWithP1363(string bundle, string signature, string publicKey)
    {
        using var key = System.Security.Cryptography.ECDsa.Create();
        key.ImportFromPem(publicKey);
        return key.VerifyData(Encoding.UTF8.GetBytes(bundle), Convert.FromBase64String(signature), System.Security.Cryptography.HashAlgorithmName.SHA256, System.Security.Cryptography.DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
    }

    [Fact]
    public async Task Bundle_IsSignedWithTheKeyThatBundleKeyPublishes_AndExpiresIn24Hours()
    {
        var setup = await CompleteSetupAsync();
        var before = DateTimeOffset.UtcNow.AddSeconds(-2);

        var (publicKey, body) = await FetchBundleAsync(setup.DeviceToken);

        var bundleText = body["bundle"]!.GetValue<string>();
        Assert.True(VerifiesWithP1363(bundleText, body["signature"]!.GetValue<string>(), publicKey));
        Assert.False(VerifiesWithP1363(bundleText + " ", body["signature"]!.GetValue<string>(), publicKey));
        Assert.Equal(16, body["key_id"]!.GetValue<string>().Length);
        var bundle = JsonNode.Parse(bundleText)!;
        var issued = bundle["issued_at"]!.GetValue<DateTimeOffset>();
        Assert.InRange(issued, before, DateTimeOffset.UtcNow.AddSeconds(2));
        Assert.Equal(issued.AddHours(24), bundle["expires_at"]!.GetValue<DateTimeOffset>());
        Assert.Equal(setup.TerminalId, bundle["terminal_id"]!.GetValue<Guid>());
        Assert.Equal(setup.RegisterId, bundle["register_id"]!.GetValue<Guid>());
        Assert.Equal(setup.BranchId, bundle["branch_id"]!.GetValue<Guid>());
        Assert.Equal("COP", bundle["business"]!["currency"]!.GetValue<string>());
        Assert.Equal(0, bundle["business"]!["minor_units"]!.GetValue<int>());
        Assert.NotNull(bundle["business"]!["prices_include_tax"]);
    }

    [Fact]
    public async Task Bundle_HasOnlyTheActiveUsersWithAPinThatCanSellOrOpenACashSession_OfTheBranchOrGlobal()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var cashier = await CreateUserAsync("cajero");
        var supervisor = await CreateUserAsync("supervisor");
        var noPin = await CreateUserAsync("cajero", withPin: false);
        var disabled = await CreateUserAsync("cajero");
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/v1/users/{disabled.Id}/disable", null)).StatusCode);
        var service = await CreateUserAsync("cajero");
        await ExecuteSqlAsync("UPDATE identity.users SET is_service_account = true WHERE id = @id", ("id", service.Id));
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/v1/roles", new { code = "solo-lectura", name = "Solo lectura", permissions = new[] { "catalog.read" } }, Json)).StatusCode);
        var reader = await CreateUserAsync("solo-lectura");
        var south = await admin.PostAsJsonAsync("/api/v1/branches", new { code = "sur", name = "Sur", timezone = "America/Bogota" }, Json);
        var southId = (await ReadAsync(south))["id"]!.GetValue<Guid>();
        var otherBranchUser = await admin.PostAsJsonAsync("/api/v1/users", new { username = "cajero-sur", full_name = "Cajero Sur", password = TestPassword, pin = NextPin(), must_change_password = false, roles = new[] { new { role_code = "cajero", branch_id = southId } } }, Json);
        Assert.Equal(HttpStatusCode.Created, otherBranchUser.StatusCode);
        var branchUser = await admin.PostAsJsonAsync("/api/v1/users", new { username = "cajero-sede", full_name = "Cajero Sede", password = TestPassword, pin = NextPin(), must_change_password = false, roles = new[] { new { role_code = "cajero", branch_id = setup.BranchId } } }, Json);
        Assert.Equal(HttpStatusCode.Created, branchUser.StatusCode);

        var (_, body) = await FetchBundleAsync(setup.DeviceToken);

        var users = JsonNode.Parse(body["bundle"]!.GetValue<string>())!["users"]!.AsArray();
        var names = users.Select(user => user!["username"]!.GetValue<string>()).ToList();
        Assert.Contains(cashier.Username, names);
        Assert.Contains(supervisor.Username, names);
        Assert.Contains(setup.AdminUsername, names);
        Assert.Contains("cajero-sede", names);
        Assert.DoesNotContain(noPin.Username, names);
        Assert.DoesNotContain(disabled.Username, names);
        Assert.DoesNotContain(service.Username, names);
        Assert.DoesNotContain(reader.Username, names);
        Assert.DoesNotContain("cajero-sur", names);
        var entry = users.Single(user => user!["username"]!.GetValue<string>() == cashier.Username)!;
        Assert.Equal(await ScalarAsync<string>("SELECT pin_hash FROM identity.users WHERE id = @id", ("id", cashier.Id)), entry["pin_hash"]!.GetValue<string>());
        Assert.StartsWith("$argon2id$", entry["pin_hash"]!.GetValue<string>());
        Assert.Contains("sales.create", entry["permissions"]!.AsArray().Select(code => code!.GetValue<string>()));
        Assert.NotEmpty(entry["display_name"]!.GetValue<string>());
    }

    [Fact]
    public async Task Bundle_LeavesOutTheUsersThatAreLockedNow_AndKeepsTheOnesWhoseLockExpired()
    {
        var setup = await CompleteSetupAsync();
        var locked = await CreateUserAsync("cajero");
        var expired = await CreateUserAsync("cajero");
        var free = await CreateUserAsync("cajero");
        await ExecuteSqlAsync("UPDATE identity.users SET locked_until = now() + interval '1 hour' WHERE id = @id", ("id", locked.Id));
        await ExecuteSqlAsync("UPDATE identity.users SET locked_until = now() - interval '1 hour' WHERE id = @id", ("id", expired.Id));

        var (_, body) = await FetchBundleAsync(setup.DeviceToken);

        var names = JsonNode.Parse(body["bundle"]!.GetValue<string>())!["users"]!.AsArray().Select(user => user!["username"]!.GetValue<string>()).ToList();
        Assert.DoesNotContain(locked.Username, names);
        Assert.Contains(expired.Username, names);
        Assert.Contains(free.Username, names);
    }

    [Fact]
    public async Task Bundle_PaymentMethods_StoreCreditAndGatewayMethodsAreNotAllowedOffline()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/v1/payment-methods", new { code = "fiado", name = "Fiado", kind = "STORE_CREDIT", requires_reference = false, sort_order = 9 }, Json)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/v1/payment-methods", new { code = "wallet", name = "Billetera", kind = "OTHER", requires_reference = true, sort_order = 10, plugin_provider = "acme-pay" }, Json)).StatusCode);

        var (_, body) = await FetchBundleAsync(setup.DeviceToken);

        var methods = JsonNode.Parse(body["bundle"]!.GetValue<string>())!["payment_methods"]!.AsArray();
        bool Allowed(string code) => methods.Single(method => method!["code"]!.GetValue<string>() == code)!["offline_allowed"]!.GetValue<bool>();
        Assert.True(Allowed("cash"));
        Assert.False(Allowed("fiado"));
        Assert.False(Allowed("wallet"));
        Assert.Equal("STORE_CREDIT", methods.Single(method => method!["code"]!.GetValue<string>() == "fiado")!["type"]!.GetValue<string>());
    }

    [Fact]
    public async Task Bundle_CatalogCursor_IsTheCursorOfTheLastChangeOfTheSnapshot()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        Assert.Null(JsonNode.Parse((await FetchBundleAsync(setup.DeviceToken)).Body["bundle"]!.GetValue<string>())!["catalog_cursor"]);
        foreach (var name in new[] { "Alfa", "Beta" })
        {
            var product = await admin.PostAsJsonAsync("/api/v1/products", new { name, variant = new { sku = name.ToUpperInvariant(), price = "1000.0000", cost = "500.0000" } }, Json);
            Assert.True(HttpStatusCode.Created == product.StatusCode, await product.Content.ReadAsStringAsync());
        }

        var snapshot = await ReadAsync(await admin.GetAsync("/api/v1/pos/catalog-snapshot"));
        var (_, body) = await FetchBundleAsync(setup.DeviceToken);

        var cursor = JsonNode.Parse(body["bundle"]!.GetValue<string>())!["catalog_cursor"]!.GetValue<string>();
        Assert.Equal(snapshot["next_cursor"]!.GetValue<string>(), cursor);
        Assert.Equal(cursor, snapshot["catalog_version"]!.GetValue<string>());
        Assert.Empty((await ReadAsync(await admin.GetAsync($"/api/v1/pos/catalog-snapshot?since={cursor}")))["changed"]!.AsArray());
    }

    [Fact]
    public async Task Bundle_NeedsAnActiveTerminal_AndTheAuditEntryHasNoHashes()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var (otherId, otherToken) = await PairTerminalAsync(admin, setup.RegisterId);

        Assert.Equal(HttpStatusCode.Unauthorized, (await DeviceAsync(HttpMethod.Get, "/api/v1/terminals/current/offline-bundle", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await DeviceAsync(HttpMethod.Get, "/api/v1/terminals/current/offline-bundle", "not-a-token")).StatusCode);
        await FetchBundleAsync(setup.DeviceToken);
        await admin.PostAsync($"/api/v1/terminals/{otherId}/revoke", null);
        Assert.Equal(HttpStatusCode.Unauthorized, (await DeviceAsync(HttpMethod.Get, "/api/v1/terminals/current/offline-bundle", otherToken)).StatusCode);

        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'sync.offline_bundle.issued'"));
        var entry = await ScalarAsync<string>("SELECT to_jsonb(a)::text FROM platform.audit_log a WHERE action = 'sync.offline_bundle.issued'");
        Assert.DoesNotContain("argon2", entry, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(setup.TerminalId.ToString(), entry, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Bundle_WithoutASigningKey_Is503_AndSoIsThePublicKey()
    {
        var setup = await CompleteSetupAsync();
        var options = Services.GetRequiredService<IOptionsMonitor<OpenPos.Modules.Sync.Infrastructure.Services.SyncOptions>>().CurrentValue;
        var configured = options.BundleSigningKey;
        options.BundleSigningKey = null;
        try
        {
            var bundle = await DeviceAsync(HttpMethod.Get, "/api/v1/terminals/current/offline-bundle", setup.DeviceToken);
            var key = await Client.GetAsync("/api/v1/sync/bundle-key");

            Assert.Equal(HttpStatusCode.ServiceUnavailable, bundle.StatusCode);
            Assert.Equal("SYNC_SIGNING_KEY_NOT_CONFIGURED", await CodeOf(bundle));
            Assert.Equal(HttpStatusCode.ServiceUnavailable, key.StatusCode);
            Assert.Equal("SYNC_SIGNING_KEY_NOT_CONFIGURED", await CodeOf(key));
            Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'sync.offline_bundle.issued'"));
        }
        finally
        {
            options.BundleSigningKey = configured;
        }
    }

    // ----- settings (RN-3) -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task SyncSettings_ReadTheDefault_AndUpdateWithIfMatch()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();

        var read = await admin.GetAsync("/api/v1/settings/sync");
        var missing = await WithIfMatchAsync(admin, HttpMethod.Patch, "/api/v1/settings/sync", null, new { ticket_block_size = 50 });
        var stale = await WithIfMatchAsync(admin, HttpMethod.Patch, "/api/v1/settings/sync", "\"9\"", new { ticket_block_size = 50 });
        var ok = await WithIfMatchAsync(admin, HttpMethod.Patch, "/api/v1/settings/sync", read.Headers.ETag!.Tag, new { ticket_block_size = 50 });
        var again = await WithIfMatchAsync(admin, HttpMethod.Patch, "/api/v1/settings/sync", read.Headers.ETag.Tag, new { ticket_block_size = 60 });

        Assert.Equal(200, (await ReadAsync(read))["ticket_block_size"]!.GetValue<int>());
        Assert.Equal("\"0\"", read.Headers.ETag.Tag);
        Assert.Equal(((HttpStatusCode)428, "PRECONDITION_REQUIRED"), (missing.StatusCode, await CodeOf(missing)));
        Assert.Equal((HttpStatusCode.PreconditionFailed, "VERSION_MISMATCH"), (stale.StatusCode, await CodeOf(stale)));
        Assert.True(HttpStatusCode.OK == ok.StatusCode, await ok.Content.ReadAsStringAsync());
        Assert.Equal(50, (await ReadAsync(ok))["ticket_block_size"]!.GetValue<int>());
        Assert.Equal((HttpStatusCode.PreconditionFailed, "VERSION_MISMATCH"), (again.StatusCode, await CodeOf(again)));
        var current = await admin.GetAsync("/api/v1/settings/sync");
        Assert.Equal(50, (await ReadAsync(current))["ticket_block_size"]!.GetValue<int>());
        Assert.NotEqual(read.Headers.ETag.Tag, current.Headers.ETag!.Tag);
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'sync.settings.updated'"));
    }

    [Theory]
    [InlineData(9)]
    [InlineData(10001)]
    [InlineData(-1)]
    public async Task SyncSettings_ASizeOutOfRange_IsRejectedAndNothingIsStored(int size)
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();

        var response = await WithIfMatchAsync(admin, HttpMethod.Patch, "/api/v1/settings/sync", "\"0\"", new { ticket_block_size = size });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", await CodeOf(response));
        Assert.Equal(200, (await ReadAsync(await admin.GetAsync("/api/v1/settings/sync")))["ticket_block_size"]!.GetValue<int>());
    }

    [Fact]
    public async Task SyncSettings_ConflictPiiRetentionDays_DefaultsTo90_AndIsUpdatedWithoutTouchingTheBlockSize()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var read = await admin.GetAsync("/api/v1/settings/sync");

        var ok = await WithIfMatchAsync(admin, HttpMethod.Patch, "/api/v1/settings/sync", read.Headers.ETag!.Tag, new { conflict_pii_retention_days = 30 });

        Assert.Equal(90, (await ReadAsync(read))["conflict_pii_retention_days"]!.GetValue<int>());
        Assert.True(HttpStatusCode.OK == ok.StatusCode, await ok.Content.ReadAsStringAsync());
        var current = await ReadAsync(await admin.GetAsync("/api/v1/settings/sync"));
        Assert.Equal(30, current["conflict_pii_retention_days"]!.GetValue<int>());
        Assert.Equal(200, current["ticket_block_size"]!.GetValue<int>());
    }

    [Theory]
    [InlineData(6)]
    [InlineData(3651)]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task SyncSettings_ARetentionOutOfRange_IsRejectedAndNothingIsStored(int days)
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();

        var response = await WithIfMatchAsync(admin, HttpMethod.Patch, "/api/v1/settings/sync", "\"0\"", new { conflict_pii_retention_days = days });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("VALIDATION_FAILED", await CodeOf(response));
        Assert.Contains("conflict_pii_retention_days", await response.Content.ReadAsStringAsync());
        Assert.Equal(90, (await ReadAsync(await admin.GetAsync("/api/v1/settings/sync")))["conflict_pii_retention_days"]!.GetValue<int>());
    }

    [Fact]
    public async Task SyncSettings_NeedTheBranchesPermission()
    {
        await CompleteSetupAsync();
        var cashier = await CreateCashierClientAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.Client.GetAsync("/api/v1/settings/sync")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await WithIfMatchAsync(cashier.Client, HttpMethod.Patch, "/api/v1/settings/sync", "\"0\"", new { ticket_block_size = 50 })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client.GetAsync("/api/v1/settings/sync")).StatusCode);
    }

    // ----- sales column (RN-5) ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task Sales_HaveANullableCatalogSnapshotVersionColumn()
    {
        Assert.Equal(
            "YES",
            await ScalarAsync<string>("SELECT is_nullable FROM information_schema.columns WHERE table_schema = 'sales' AND table_name = 'sales' AND column_name = 'catalog_snapshot_version'"));
    }
}
