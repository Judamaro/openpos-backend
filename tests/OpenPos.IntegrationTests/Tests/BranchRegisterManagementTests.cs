// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CFG-04 (complete): branches, registers and terminals administration, with its events, audit entries, If-Match and error codes.</summary>
public sealed class BranchRegisterManagementTests(OpenPosFixture fixture) : CashTestBase(fixture)
{
    private static Task<HttpResponseMessage> WithIfMatchAsync(HttpClient client, HttpMethod method, string url, string? ifMatch, object? body = null)
    {
        var request = new HttpRequestMessage(method, url) { Content = JsonContent.Create(body ?? new { }, options: Json) };
        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return client.SendAsync(request);
    }

    private async Task<JsonNode> CreateBranchAsync(HttpClient admin, string code, string name = "Sucursal Sur")
    {
        var response = await PostAsync(admin, "/api/v1/branches", new { code, name, timezone = "America/Bogota" });
        return await OkAsync(response, HttpStatusCode.Created);
    }

    private async Task<JsonNode> CreateRegisterAsync(HttpClient admin, Guid branchId, string code, string? prefix = null, long? next = null)
    {
        var response = await PostAsync(admin, "/api/v1/registers", new { branch_id = branchId, code, name = $"Caja {code}", ticket_prefix = prefix, next_ticket_number = next });
        return await OkAsync(response, HttpStatusCode.Created);
    }

    private static string Version(JsonNode node) => $"\"{node["version"]!.GetValue<int>()}\"";

    private async Task<JsonNode> GetFreshAsync(HttpClient admin, string url) => await OkAsync(await admin.GetAsync(url));

    // ----- branches ------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Create_branch_returns_201_with_etag_event_and_audit_and_stores_the_code_in_upper_case()
    {
        var admin = await CreateAdminClientAsync();

        var response = await PostAsync(admin, "/api/v1/branches", new { code = "sur-1", name = "Sucursal Sur", address = "Calle 9", timezone = "America/Bogota", fiscal_establishment_code = "EST-9" });

        var body = await OkAsync(response, HttpStatusCode.Created);
        Assert.Equal("SUR-1", body["code"]!.GetValue<string>());
        Assert.Equal("ACTIVE", body["status"]!.GetValue<string>());
        Assert.False(body["is_main"]!.GetValue<bool>());
        Assert.Equal("\"1\"", ETagOf(response));
        Assert.Equal($"/api/v1/branches/{body["id"]!.GetValue<Guid>()}", response.Headers.Location!.OriginalString);
        Assert.Equal(1, await OutboxCountAsync("branch.created"));
        Assert.Equal(1, await AuditCountAsync("branch.created"));
    }

    [Fact]
    public async Task Create_branch_with_a_taken_code_ignoring_case_is_409_BRANCH_CODE_TAKEN()
    {
        var admin = await CreateAdminClientAsync();
        await CreateBranchAsync(admin, "SUR");

        var duplicate = await PostAsync(admin, "/api/v1/branches", new { code = "sur", name = "Otra" });

        Assert.Equal((HttpStatusCode.Conflict, "BRANCH_CODE_TAKEN"), await FailureAsync(duplicate));
    }

    [Fact]
    public async Task Create_branch_with_a_deactivated_branch_code_is_still_taken()
    {
        var admin = await CreateAdminClientAsync();
        var branch = await CreateBranchAsync(admin, "SUR");
        await OkAsync(await WithIfMatchAsync(admin, HttpMethod.Post, $"/api/v1/branches/{IdOf(branch)}/deactivate", Version(branch)));

        var duplicate = await PostAsync(admin, "/api/v1/branches", new { code = "SUR", name = "Otra" });

        Assert.Equal((HttpStatusCode.Conflict, "BRANCH_CODE_TAKEN"), await FailureAsync(duplicate));
    }

    [Theory]
    [InlineData("A", "Sur")]
    [InlineData("TOOLONGCODE1", "Sur")]
    [InlineData("SU R", "Sur")]
    [InlineData("SUR", "")]
    public async Task Create_branch_with_malformed_data_is_400_VALIDATION_FAILED(string code, string name)
    {
        var admin = await CreateAdminClientAsync();

        var response = await PostAsync(admin, "/api/v1/branches", new { code, name });

        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await FailureAsync(response));
    }

    [Fact]
    public async Task Concurrent_creations_of_the_same_branch_code_create_one_branch()
    {
        var admin = await CreateAdminClientAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => PostAsync(admin, "/api/v1/branches", new { code = "RACE", name = "Carrera" })));

        Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.Created));
        Assert.All(responses.Where(response => response.StatusCode != HttpStatusCode.Created), response => Assert.Equal(HttpStatusCode.Conflict, response.StatusCode));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM organization.branches WHERE code = 'RACE'"));
    }

    [Fact]
    public async Task Patch_branch_requires_If_Match_and_keeps_the_code_immutable()
    {
        var admin = await CreateAdminClientAsync();
        var branch = await CreateBranchAsync(admin, "SUR");
        var url = $"/api/v1/branches/{IdOf(branch)}";

        var missing = await WithIfMatchAsync(admin, HttpMethod.Patch, url, null, new { name = "Nuevo" });
        var stale = await WithIfMatchAsync(admin, HttpMethod.Patch, url, "\"99\"", new { name = "Nuevo" });
        var ok = await WithIfMatchAsync(admin, HttpMethod.Patch, url, Version(branch), new { code = "OTRO", name = "Nuevo", phone = "3001112233", timezone = "" });

        Assert.Equal(((HttpStatusCode)428, "PRECONDITION_REQUIRED"), await FailureAsync(missing));
        Assert.Equal((HttpStatusCode.PreconditionFailed, "VERSION_MISMATCH"), await FailureAsync(stale));
        var body = await OkAsync(ok);
        Assert.Equal("SUR", body["code"]!.GetValue<string>());
        Assert.Equal("Nuevo", body["name"]!.GetValue<string>());
        Assert.Null(body["timezone"]);
        Assert.Equal("\"2\"", ETagOf(ok));
        Assert.Equal(1, await OutboxCountAsync("branch.updated"));
        Assert.Equal(1, await AuditCountAsync("branch.updated"));
    }

    [Fact]
    public async Task Patch_branch_with_an_invalid_timezone_is_400()
    {
        var admin = await CreateAdminClientAsync();
        var branch = await CreateBranchAsync(admin, "SUR");

        var response = await WithIfMatchAsync(admin, HttpMethod.Patch, $"/api/v1/branches/{IdOf(branch)}", Version(branch), new { timezone = "Mars/Olympus" });

        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await FailureAsync(response));
    }

    [Fact]
    public async Task Deactivating_the_main_branch_is_409_BRANCH_IS_MAIN()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var main = await GetFreshAsync(admin, $"/api/v1/branches/{setup.BranchId}");

        var response = await WithIfMatchAsync(admin, HttpMethod.Post, $"/api/v1/branches/{setup.BranchId}/deactivate", Version(main));

        Assert.Equal((HttpStatusCode.Conflict, "BRANCH_IS_MAIN"), await FailureAsync(response));
    }

    [Fact]
    public async Task Deactivating_a_register_waits_for_a_pairing_in_flight_and_never_leaves_an_active_terminal_behind()
    {
        var admin = await CreateAdminClientAsync();
        var branch = await CreateBranchAsync(admin, "SUR");
        var register = await CreateRegisterAsync(admin, IdOf(branch), "C1", "S-");
        var registerId = IdOf(register);
        var codeResponse = await admin.PostAsync($"/api/v1/registers/{registerId}/pairing-codes", null);
        var code = (await OkAsync(codeResponse))["code"]!.GetValue<string>();
        await using var holder = new NpgsqlConnection(Fixture.ConnectionString);
        await holder.OpenAsync();
        await using var transaction = await holder.BeginTransactionAsync();
        await using (var hold = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))", holder, transaction))
        {
            hold.Parameters.AddWithValue("key", $"organization.register-terminals:{registerId:D}");
            await hold.ExecuteScalarAsync();
        }

        var pairing = Client.PostAsJsonAsync("/api/v1/terminals/pair", new { code, name = "Terminal en vuelo", platform = "tests" }, Json);
        await Task.Delay(TimeSpan.FromMilliseconds(500));
        var deactivating = WithIfMatchAsync(admin, HttpMethod.Post, $"/api/v1/registers/{registerId}/deactivate", Version(register));

        Assert.NotSame(deactivating, await Task.WhenAny(deactivating, Task.Delay(TimeSpan.FromSeconds(1.5))));
        await transaction.CommitAsync();
        var paired = await pairing.WaitAsync(TimeSpan.FromSeconds(30));
        var deactivated = await deactivating.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(HttpStatusCode.OK, deactivated.StatusCode);
        Assert.Equal("INACTIVE", await ScalarAsync<string>("SELECT status FROM organization.registers WHERE id = @id", ("id", registerId)));
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM organization.terminals WHERE register_id = @id AND status = 'ACTIVE'", ("id", registerId)));
        Assert.True(paired.StatusCode is HttpStatusCode.OK or HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity or HttpStatusCode.Conflict or HttpStatusCode.NotFound, paired.StatusCode.ToString());
    }

    [Fact]
    public async Task Deactivating_a_branch_with_active_registers_is_409_until_they_are_deactivated_and_it_can_be_reactivated()
    {
        var admin = await CreateAdminClientAsync();
        var branch = await CreateBranchAsync(admin, "SUR");
        var register = await CreateRegisterAsync(admin, IdOf(branch), "C1", "S-");
        var branchUrl = $"/api/v1/branches/{IdOf(branch)}";

        var blocked = await WithIfMatchAsync(admin, HttpMethod.Post, $"{branchUrl}/deactivate", Version(branch));
        await OkAsync(await WithIfMatchAsync(admin, HttpMethod.Post, $"/api/v1/registers/{IdOf(register)}/deactivate", Version(register)));
        var deactivated = await WithIfMatchAsync(admin, HttpMethod.Post, $"{branchUrl}/deactivate", Version(branch));
        var inactive = await OkAsync(deactivated);
        var activated = await OkAsync(await WithIfMatchAsync(admin, HttpMethod.Post, $"{branchUrl}/activate", Version(inactive)));

        Assert.Equal((HttpStatusCode.Conflict, "BRANCH_HAS_ACTIVE_REGISTERS"), await FailureAsync(blocked));
        Assert.Equal("INACTIVE", inactive["status"]!.GetValue<string>());
        Assert.Equal("ACTIVE", activated["status"]!.GetValue<string>());
        Assert.Equal(1, await OutboxCountAsync("branch.deactivated"));
        Assert.Equal(1, await OutboxCountAsync("branch.activated"));
        Assert.Equal(1, await AuditCountAsync("branch.deactivated"));
        Assert.Equal(1, await AuditCountAsync("branch.activated"));
    }

    [Fact]
    public async Task Branch_actions_require_If_Match()
    {
        var admin = await CreateAdminClientAsync();
        var branch = await CreateBranchAsync(admin, "SUR");

        var missing = await WithIfMatchAsync(admin, HttpMethod.Post, $"/api/v1/branches/{IdOf(branch)}/deactivate", null);
        var stale = await WithIfMatchAsync(admin, HttpMethod.Post, $"/api/v1/branches/{IdOf(branch)}/make-main", "\"7\"");

        Assert.Equal(((HttpStatusCode)428, "PRECONDITION_REQUIRED"), await FailureAsync(missing));
        Assert.Equal((HttpStatusCode.PreconditionFailed, "VERSION_MISMATCH"), await FailureAsync(stale));
    }

    [Fact]
    public async Task Make_main_moves_the_flag_atomically_and_exactly_one_branch_stays_main()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var branch = await CreateBranchAsync(admin, "SUR");

        var promoted = await OkAsync(await WithIfMatchAsync(admin, HttpMethod.Post, $"/api/v1/branches/{IdOf(branch)}/make-main", Version(branch)));

        Assert.True(promoted["is_main"]!.GetValue<bool>());
        Assert.False((await GetFreshAsync(admin, $"/api/v1/branches/{setup.BranchId}"))["is_main"]!.GetValue<bool>());
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM organization.branches WHERE is_main"));
        Assert.Equal(2, await OutboxCountAsync("branch.updated"));
        Assert.Equal(1, await AuditCountAsync("branch.made_main"));
        // The former main branch can now be deactivated once it has no active registers.
        var former = await GetFreshAsync(admin, $"/api/v1/branches/{setup.BranchId}");
        Assert.Equal(2, former["version"]!.GetValue<int>());
    }

    [Fact]
    public async Task Make_main_of_an_inactive_branch_is_409_BRANCH_INACTIVE()
    {
        var admin = await CreateAdminClientAsync();
        var branch = await CreateBranchAsync(admin, "SUR");
        var inactive = await OkAsync(await WithIfMatchAsync(admin, HttpMethod.Post, $"/api/v1/branches/{IdOf(branch)}/deactivate", Version(branch)));

        var response = await WithIfMatchAsync(admin, HttpMethod.Post, $"/api/v1/branches/{IdOf(inactive)}/make-main", Version(inactive));

        Assert.Equal((HttpStatusCode.Conflict, "BRANCH_INACTIVE"), await FailureAsync(response));
    }

    [Fact]
    public async Task Branch_list_filters_by_status_and_rejects_an_unknown_status()
    {
        var admin = await CreateAdminClientAsync();
        var branch = await CreateBranchAsync(admin, "SUR");
        await OkAsync(await WithIfMatchAsync(admin, HttpMethod.Post, $"/api/v1/branches/{IdOf(branch)}/deactivate", Version(branch)));

        var inactive = await GetFreshAsync(admin, "/api/v1/branches?status=INACTIVE");
        var active = await GetFreshAsync(admin, "/api/v1/branches?status=active");
        var all = await GetFreshAsync(admin, "/api/v1/branches");
        var bad = await admin.GetAsync("/api/v1/branches?status=SOMETHING");

        Assert.Equal(["SUR"], inactive["data"]!.AsArray().Select(node => node!["code"]!.GetValue<string>()).ToArray());
        Assert.Equal(["MAIN"], active["data"]!.AsArray().Select(node => node!["code"]!.GetValue<string>()).ToArray());
        Assert.Equal(2, all["data"]!.AsArray().Count);
        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await FailureAsync(bad));
    }

    [Fact]
    public async Task Branch_administration_needs_the_branches_permission()
    {
        var cashier = await CreateCashierClientAsync();

        var response = await PostAsync(cashier.Client, "/api/v1/branches", new { code = "SUR", name = "Sur" });

        Assert.Equal((HttpStatusCode.Forbidden, "FORBIDDEN"), await FailureAsync(response));
    }

    [Fact]
    public async Task The_branch_and_register_created_by_the_setup_stay_valid_and_editable()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();

        var branch = await GetFreshAsync(admin, $"/api/v1/branches/{setup.BranchId}");
        var register = await GetFreshAsync(admin, $"/api/v1/registers/{setup.RegisterId}");
        var renamed = await OkAsync(await WithIfMatchAsync(admin, HttpMethod.Patch, $"/api/v1/registers/{setup.RegisterId}", Version(register), new { name = "Caja principal" }));

        Assert.True(branch["is_main"]!.GetValue<bool>());
        Assert.Equal("MAIN", branch["code"]!.GetValue<string>());
        Assert.Equal("Caja principal", renamed["name"]!.GetValue<string>());
        Assert.Equal("A-", renamed["ticket_prefix"]!.GetValue<string>());
    }

    // ----- registers ------------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Create_register_returns_201_and_publishes_the_event()
    {
        var admin = await CreateAdminClientAsync();
        var branch = await CreateBranchAsync(admin, "SUR");

        var response = await PostAsync(admin, "/api/v1/registers", new { branch_id = IdOf(branch), code = "c2", name = "Caja 2", ticket_prefix = "s2-", next_ticket_number = 50 });

        var body = await OkAsync(response, HttpStatusCode.Created);
        Assert.Equal("C2", body["code"]!.GetValue<string>());
        Assert.Equal("S2-", body["ticket_prefix"]!.GetValue<string>());
        Assert.Equal(50, body["next_ticket_number"]!.GetValue<long>());
        Assert.Equal("ACTIVE", body["status"]!.GetValue<string>());
        Assert.Equal(1, await OutboxCountAsync("register.created"));
        Assert.Equal(1, await AuditCountAsync("register.created"));
    }

    [Fact]
    public async Task Create_register_in_an_inactive_branch_is_409_BRANCH_INACTIVE()
    {
        var admin = await CreateAdminClientAsync();
        var branch = await CreateBranchAsync(admin, "SUR");
        await OkAsync(await WithIfMatchAsync(admin, HttpMethod.Post, $"/api/v1/branches/{IdOf(branch)}/deactivate", Version(branch)));

        var response = await PostAsync(admin, "/api/v1/registers", new { branch_id = IdOf(branch), code = "C1", name = "Caja 1" });

        Assert.Equal((HttpStatusCode.Conflict, "BRANCH_INACTIVE"), await FailureAsync(response));
    }

    [Fact]
    public async Task Create_register_with_an_unknown_branch_is_404_and_without_branch_is_400()
    {
        var admin = await CreateAdminClientAsync();

        var unknown = await PostAsync(admin, "/api/v1/registers", new { branch_id = Guid.NewGuid(), code = "C1", name = "Caja" });
        var missing = await PostAsync(admin, "/api/v1/registers", new { code = "C1", name = "Caja" });

        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await FailureAsync(missing));
    }

    [Fact]
    public async Task Register_codes_are_unique_within_the_branch_but_reusable_in_another_one()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var branch = await CreateBranchAsync(admin, "SUR");
        await CreateRegisterAsync(admin, IdOf(branch), "C1", "S-");

        var duplicate = await PostAsync(admin, "/api/v1/registers", new { branch_id = IdOf(branch), code = "c1", name = "Otra", ticket_prefix = "S2-" });
        var elsewhere = await PostAsync(admin, "/api/v1/registers", new { branch_id = setup.BranchId, code = "C1", name = "Otra", ticket_prefix = "M2-" });

        Assert.Equal((HttpStatusCode.Conflict, "REGISTER_CODE_TAKEN"), await FailureAsync(duplicate));
        Assert.Equal(HttpStatusCode.Created, elsewhere.StatusCode);
    }

    [Fact]
    public async Task Ticket_prefixes_are_unique_among_all_registers_ignoring_case()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var branch = await CreateBranchAsync(admin, "SUR");

        var onCreate = await PostAsync(admin, "/api/v1/registers", new { branch_id = IdOf(branch), code = "C1", name = "Caja", ticket_prefix = "a-" });
        var second = await CreateRegisterAsync(admin, IdOf(branch), "C2", "B-");
        var onPatch = await WithIfMatchAsync(admin, HttpMethod.Patch, $"/api/v1/registers/{IdOf(second)}", Version(second), new { ticket_prefix = "A-" });

        Assert.Equal((HttpStatusCode.Conflict, "TICKET_PREFIX_TAKEN"), await FailureAsync(onCreate));
        Assert.Equal((HttpStatusCode.Conflict, "TICKET_PREFIX_TAKEN"), await FailureAsync(onPatch));
        Assert.Equal(setup.RegisterId, await ScalarAsync<Guid>("SELECT id FROM organization.registers WHERE ticket_prefix = 'A-'"));
    }

    [Fact]
    public async Task The_ticket_number_can_go_up_but_not_down()
    {
        var admin = await CreateAdminClientAsync();
        var branch = await CreateBranchAsync(admin, "SUR");
        var register = await CreateRegisterAsync(admin, IdOf(branch), "C1", "S-");
        var url = $"/api/v1/registers/{IdOf(register)}";

        var raised = await OkAsync(await WithIfMatchAsync(admin, HttpMethod.Patch, url, Version(register), new { next_ticket_number = 120 }));
        var lowered = await WithIfMatchAsync(admin, HttpMethod.Patch, url, Version(raised), new { next_ticket_number = 100 });

        Assert.Equal(120, raised["next_ticket_number"]!.GetValue<long>());
        Assert.Equal(((HttpStatusCode)422, "TICKET_NUMBER_DECREASE"), await FailureAsync(lowered));
        Assert.Equal(120, (await GetFreshAsync(admin, url))["next_ticket_number"]!.GetValue<long>());
    }

    [Fact]
    public async Task Changing_the_ticket_number_audits_the_old_and_the_new_value()
    {
        var admin = await CreateAdminClientAsync();
        var branch = await CreateBranchAsync(admin, "SUR");
        var register = await CreateRegisterAsync(admin, IdOf(branch), "C1", "S-", 5);

        await OkAsync(await WithIfMatchAsync(admin, HttpMethod.Patch, $"/api/v1/registers/{IdOf(register)}", Version(register), new { next_ticket_number = 120 }));

        Assert.Equal(5, await ScalarAsync<long>("SELECT (before->>'next_ticket_number')::bigint FROM platform.audit_log WHERE action = 'register.updated'"));
        Assert.Equal(120, await ScalarAsync<long>("SELECT (after->>'next_ticket_number')::bigint FROM platform.audit_log WHERE action = 'register.updated'"));
        Assert.Equal(1, await OutboxCountAsync("register.updated"));
    }

    [Fact]
    public async Task Patch_register_requires_If_Match()
    {
        var admin = await CreateAdminClientAsync();
        var branch = await CreateBranchAsync(admin, "SUR");
        var register = await CreateRegisterAsync(admin, IdOf(branch), "C1", "S-");
        var url = $"/api/v1/registers/{IdOf(register)}";

        var missing = await WithIfMatchAsync(admin, HttpMethod.Patch, url, null, new { name = "Nueva" });
        var stale = await WithIfMatchAsync(admin, HttpMethod.Patch, url, "\"42\"", new { name = "Nueva" });
        var deactivateMissing = await WithIfMatchAsync(admin, HttpMethod.Post, $"{url}/deactivate", null);

        Assert.Equal(((HttpStatusCode)428, "PRECONDITION_REQUIRED"), await FailureAsync(missing));
        Assert.Equal((HttpStatusCode.PreconditionFailed, "VERSION_MISMATCH"), await FailureAsync(stale));
        Assert.Equal(((HttpStatusCode)428, "PRECONDITION_REQUIRED"), await FailureAsync(deactivateMissing));
    }

    [Fact]
    public async Task Register_list_filters_by_branch_and_status()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var branch = await CreateBranchAsync(admin, "SUR");
        var register = await CreateRegisterAsync(admin, IdOf(branch), "C1", "S-");
        await OkAsync(await WithIfMatchAsync(admin, HttpMethod.Post, $"/api/v1/registers/{IdOf(register)}/deactivate", Version(register)));

        var inactive = await GetFreshAsync(admin, "/api/v1/registers?status=INACTIVE");
        var ofMain = await GetFreshAsync(admin, $"/api/v1/registers?branch_id={setup.BranchId}&status=ACTIVE");
        var ofSur = await GetFreshAsync(admin, $"/api/v1/registers?branch_id={IdOf(branch)}&status=ACTIVE");

        Assert.Equal([IdOf(register)], inactive["data"]!.AsArray().Select(node => IdOf(node!)).ToArray());
        Assert.Equal([setup.RegisterId], ofMain["data"]!.AsArray().Select(node => IdOf(node!)).ToArray());
        Assert.Empty(ofSur["data"]!.AsArray());
    }

    // ----- deactivating a register ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Deactivating_a_register_revokes_its_terminals_and_their_device_tokens_stop_authenticating()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var branch = await CreateBranchAsync(admin, "SUR");
        var register = await CreateRegisterAsync(admin, IdOf(branch), "C2", "S2-");
        var (first, firstToken) = await PairTerminalAsync(admin, IdOf(register), "Tablet 1");
        var (second, _) = await PairTerminalAsync(admin, IdOf(register), "Tablet 2");

        var response = await WithIfMatchAsync(admin, HttpMethod.Post, $"/api/v1/registers/{IdOf(register)}/deactivate", Version(register));

        var body = await OkAsync(response);
        Assert.Equal("INACTIVE", body["status"]!.GetValue<string>());
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM organization.terminals WHERE register_id = @r AND status <> 'REVOKED'", ("r", IdOf(register))));
        Assert.Equal(2, await ScalarAsync<long>("SELECT count(*) FROM organization.terminals WHERE register_id = @r AND status = 'REVOKED' AND revoked_at IS NOT NULL", ("r", IdOf(register))));
        Assert.Equal(2, await OutboxCountAsync("terminal.revoked"));
        Assert.Equal(1, await OutboxCountAsync("register.deactivated"));
        Assert.Equal(2, await AuditCountAsync("terminal.revoked"));
        Assert.Equal(1, await AuditCountAsync("register.deactivated"));
        using var heartbeat = new HttpRequestMessage(HttpMethod.Post, "/api/v1/terminals/current/heartbeat") { Content = JsonContent.Create(new { }, options: Json) };
        heartbeat.Headers.Add("X-Device-Token", firstToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client.SendAsync(heartbeat)).StatusCode);
        Assert.Equal(["REVOKED", "REVOKED"], (await GetFreshAsync(admin, $"/api/v1/terminals?register_id={IdOf(register)}"))["data"]!.AsArray().Select(node => node!["status"]!.GetValue<string>()).ToArray());
        Assert.NotEqual(first, second);
        Assert.Equal("ACTIVE", (await GetFreshAsync(admin, $"/api/v1/terminals/{setup.TerminalId}"))["status"]!.GetValue<string>());
    }

    [Fact]
    public async Task Deactivating_a_register_with_an_open_cash_session_is_409_REGISTER_HAS_OPEN_SESSION()
    {
        var cashier = await CreateCashierClientAsync();
        var admin = await CreateAdminClientAsync();
        await OpenAsync(cashier.Client, cashier.RegisterId);
        var register = await GetFreshAsync(admin, $"/api/v1/registers/{cashier.RegisterId}");

        var response = await WithIfMatchAsync(admin, HttpMethod.Post, $"/api/v1/registers/{cashier.RegisterId}/deactivate", Version(register));

        Assert.Equal((HttpStatusCode.Conflict, "REGISTER_HAS_OPEN_SESSION"), await FailureAsync(response));
        Assert.Equal("ACTIVE", (await GetFreshAsync(admin, $"/api/v1/registers/{cashier.RegisterId}"))["status"]!.GetValue<string>());
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM organization.terminals WHERE status = 'REVOKED'"));
    }

    [Fact]
    public async Task Deactivating_a_register_with_a_closing_cash_session_is_409_REGISTER_HAS_OPEN_SESSION()
    {
        var cashier = await CreateCashierClientAsync();
        var admin = await CreateAdminClientAsync();
        var session = await OpenAsync(cashier.Client, cashier.RegisterId);
        await OkAsync(await PostAsync(cashier.Client, $"/api/v1/cash-sessions/{IdOf(session)}/start-closing"));
        var register = await GetFreshAsync(admin, $"/api/v1/registers/{cashier.RegisterId}");

        var response = await WithIfMatchAsync(admin, HttpMethod.Post, $"/api/v1/registers/{cashier.RegisterId}/deactivate", Version(register));

        Assert.Equal((HttpStatusCode.Conflict, "REGISTER_HAS_OPEN_SESSION"), await FailureAsync(response));
    }

    [Fact]
    public async Task A_register_can_be_reactivated_in_an_active_branch_but_not_in_an_inactive_one()
    {
        var admin = await CreateAdminClientAsync();
        var branch = await CreateBranchAsync(admin, "SUR");
        var register = await CreateRegisterAsync(admin, IdOf(branch), "C1", "S-");
        var inactive = await OkAsync(await WithIfMatchAsync(admin, HttpMethod.Post, $"/api/v1/registers/{IdOf(register)}/deactivate", Version(register)));
        var inactiveBranch = await OkAsync(await WithIfMatchAsync(admin, HttpMethod.Post, $"/api/v1/branches/{IdOf(branch)}/deactivate", Version(branch)));

        var blocked = await WithIfMatchAsync(admin, HttpMethod.Post, $"/api/v1/registers/{IdOf(register)}/activate", Version(inactive));
        await OkAsync(await WithIfMatchAsync(admin, HttpMethod.Post, $"/api/v1/branches/{IdOf(branch)}/activate", Version(inactiveBranch)));
        var activated = await OkAsync(await WithIfMatchAsync(admin, HttpMethod.Post, $"/api/v1/registers/{IdOf(register)}/activate", Version(inactive)));

        Assert.Equal((HttpStatusCode.Conflict, "BRANCH_INACTIVE"), await FailureAsync(blocked));
        Assert.Equal("ACTIVE", activated["status"]!.GetValue<string>());
        Assert.Equal(1, await OutboxCountAsync("register.activated"));
        Assert.Equal(1, await AuditCountAsync("register.activated"));
    }

    // ----- REGISTER_INACTIVE ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Pairing_codes_for_an_inactive_register_are_409_REGISTER_INACTIVE()
    {
        var admin = await CreateAdminClientAsync();
        var branch = await CreateBranchAsync(admin, "SUR");
        var register = await CreateRegisterAsync(admin, IdOf(branch), "C1", "S-");
        await OkAsync(await WithIfMatchAsync(admin, HttpMethod.Post, $"/api/v1/registers/{IdOf(register)}/deactivate", Version(register)));

        var response = await admin.PostAsync($"/api/v1/registers/{IdOf(register)}/pairing-codes", null);

        Assert.Equal((HttpStatusCode.Conflict, "REGISTER_INACTIVE"), await FailureAsync(response));
    }

    [Fact]
    public async Task Pairing_codes_for_a_register_of_an_inactive_branch_are_409_REGISTER_INACTIVE()
    {
        var admin = await CreateAdminClientAsync();
        var branch = await CreateBranchAsync(admin, "SUR");
        var register = await CreateRegisterAsync(admin, IdOf(branch), "C1", "S-");
        await ExecuteSqlAsync("UPDATE organization.branches SET status = 'INACTIVE' WHERE id = @id", ("id", IdOf(branch)));

        var response = await admin.PostAsync($"/api/v1/registers/{IdOf(register)}/pairing-codes", null);

        Assert.Equal((HttpStatusCode.Conflict, "REGISTER_INACTIVE"), await FailureAsync(response));
    }

    [Fact]
    public async Task A_pairing_code_issued_before_the_register_was_deactivated_no_longer_pairs()
    {
        var admin = await CreateAdminClientAsync();
        var branch = await CreateBranchAsync(admin, "SUR");
        var register = await CreateRegisterAsync(admin, IdOf(branch), "C1", "S-");
        var code = (await OkAsync(await admin.PostAsync($"/api/v1/registers/{IdOf(register)}/pairing-codes", null)))["code"]!.GetValue<string>();
        await OkAsync(await WithIfMatchAsync(admin, HttpMethod.Post, $"/api/v1/registers/{IdOf(register)}/deactivate", Version(register)));

        var pair = await Client.PostAsJsonAsync("/api/v1/terminals/pair", new { code, name = "Tablet" }, Json);

        Assert.Equal((HttpStatusCode.BadRequest, "PAIRING_CODE_INVALID"), await FailureAsync(pair));
    }

    [Fact]
    public async Task Opening_a_cash_session_on_an_inactive_register_is_409_REGISTER_INACTIVE()
    {
        var admin = await CreateAdminClientAsync();
        var branch = await CreateBranchAsync(admin, "SUR");
        var register = await CreateRegisterAsync(admin, IdOf(branch), "C1", "S-");
        await OkAsync(await WithIfMatchAsync(admin, HttpMethod.Post, $"/api/v1/registers/{IdOf(register)}/deactivate", Version(register)));

        var response = await TryOpenAsync(admin, IdOf(register));

        Assert.Equal((HttpStatusCode.Conflict, "REGISTER_INACTIVE"), await FailureAsync(response));
    }

    [Fact]
    public async Task Opening_a_cash_session_on_a_register_of_an_inactive_branch_is_409_REGISTER_INACTIVE()
    {
        var admin = await CreateAdminClientAsync();
        var branch = await CreateBranchAsync(admin, "SUR");
        var register = await CreateRegisterAsync(admin, IdOf(branch), "C1", "S-");
        await ExecuteSqlAsync("UPDATE organization.branches SET status = 'INACTIVE' WHERE id = @id", ("id", IdOf(branch)));

        var response = await TryOpenAsync(admin, IdOf(register));

        Assert.Equal((HttpStatusCode.Conflict, "REGISTER_INACTIVE"), await FailureAsync(response));
    }

    // ----- terminals -----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Renaming_a_terminal_requires_If_Match_and_validates_the_name()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var terminal = await GetFreshAsync(admin, $"/api/v1/terminals/{setup.TerminalId}");
        var url = $"/api/v1/terminals/{setup.TerminalId}";

        var missing = await WithIfMatchAsync(admin, HttpMethod.Patch, url, null, new { name = "Barra" });
        var stale = await WithIfMatchAsync(admin, HttpMethod.Patch, url, "\"55\"", new { name = "Barra" });
        var blank = await WithIfMatchAsync(admin, HttpMethod.Patch, url, Version(terminal), new { name = "  " });
        var tooLong = await WithIfMatchAsync(admin, HttpMethod.Patch, url, Version(terminal), new { name = new string('x', 61) });
        var ok = await WithIfMatchAsync(admin, HttpMethod.Patch, url, Version(terminal), new { name = " Tablet barra " });

        Assert.Equal(((HttpStatusCode)428, "PRECONDITION_REQUIRED"), await FailureAsync(missing));
        Assert.Equal((HttpStatusCode.PreconditionFailed, "VERSION_MISMATCH"), await FailureAsync(stale));
        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await FailureAsync(blank));
        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await FailureAsync(tooLong));
        var body = await OkAsync(ok);
        Assert.Equal("Tablet barra", body["name"]!.GetValue<string>());
        Assert.Equal("\"2\"", ETagOf(ok));
        Assert.Equal(1, await AuditCountAsync("terminal.renamed"));
        Assert.False(body.AsObject().ContainsKey("device_token_hash"));
    }

    // ----- retired ticket prefixes ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task A_prefix_a_register_stopped_using_cannot_be_taken_by_another_register_but_it_can_take_it_back()
    {
        var admin = await CreateAdminClientAsync();
        var branch = await CreateBranchAsync(admin, "SUR");
        var first = await CreateRegisterAsync(admin, IdOf(branch), "C1", "S1-");
        var second = await CreateRegisterAsync(admin, IdOf(branch), "C2", "S2-");
        var firstUrl = $"/api/v1/registers/{IdOf(first)}";

        var renamed = await OkAsync(await WithIfMatchAsync(admin, HttpMethod.Patch, firstUrl, Version(first), new { ticket_prefix = "N1-" }));
        var onPatch = await WithIfMatchAsync(admin, HttpMethod.Patch, $"/api/v1/registers/{IdOf(second)}", Version(second), new { ticket_prefix = "s1-" });
        var onCreate = await PostAsync(admin, "/api/v1/registers", new { branch_id = IdOf(branch), code = "C3", name = "Caja 3", ticket_prefix = "S1-" });
        var back = await OkAsync(await WithIfMatchAsync(admin, HttpMethod.Patch, firstUrl, Version(renamed), new { ticket_prefix = "S1-" }));

        Assert.Equal((HttpStatusCode.Conflict, "TICKET_PREFIX_TAKEN"), await FailureAsync(onPatch));
        Assert.Equal((HttpStatusCode.Conflict, "TICKET_PREFIX_TAKEN"), await FailureAsync(onCreate));
        Assert.Equal("S1-", back["ticket_prefix"]!.GetValue<string>());
        Assert.Equal(["N1-"], await RetiredPrefixesAsync(IdOf(first)));
    }

    [Fact]
    public async Task Retired_prefixes_are_unique_ignoring_case_and_follow_every_change()
    {
        var admin = await CreateAdminClientAsync();
        var branch = await CreateBranchAsync(admin, "SUR");
        var register = await CreateRegisterAsync(admin, IdOf(branch), "C1", "S1-");
        var url = $"/api/v1/registers/{IdOf(register)}";

        var second = await OkAsync(await WithIfMatchAsync(admin, HttpMethod.Patch, url, Version(register), new { ticket_prefix = "S2-" }));
        await OkAsync(await WithIfMatchAsync(admin, HttpMethod.Patch, url, Version(second), new { ticket_prefix = "S3-" }));

        Assert.Equal(["S1-", "S2-"], await RetiredPrefixesAsync(IdOf(register)));
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM organization.retired_ticket_prefixes WHERE prefix = 'S3-'"));
    }

    private async Task<string[]> RetiredPrefixesAsync(Guid registerId)
    {
        var count = await ScalarAsync<long>("SELECT count(*) FROM organization.retired_ticket_prefixes WHERE register_id = @r", ("r", registerId));
        var prefixes = new List<string>();
        for (var index = 0; index < count; index++)
        {
            prefixes.Add((await ScalarAsync<string>("SELECT prefix FROM organization.retired_ticket_prefixes WHERE register_id = @r ORDER BY prefix OFFSET @o LIMIT 1", ("r", registerId), ("o", index)))!);
        }

        return [.. prefixes];
    }

    // ----- deactivation versus opening a session ---------------------------------------------------------------------------------

    [Fact]
    public async Task Deactivating_a_register_while_a_session_opens_never_leaves_an_inactive_register_with_an_open_session()
    {
        var admin = await CreateAdminClientAsync();
        var branch = await CreateBranchAsync(admin, "SUR");
        for (var round = 0; round < 12; round++)
        {
            var register = await CreateRegisterAsync(admin, IdOf(branch), $"R{round}", $"R{round}-");
            var open = Task.Run(() => TryOpenAsync(admin, IdOf(register)));
            var deactivate = Task.Run(() => WithIfMatchAsync(admin, HttpMethod.Post, $"/api/v1/registers/{IdOf(register)}/deactivate", Version(register)));
            await Task.WhenAll(open, deactivate);

            var opened = (await open).StatusCode == HttpStatusCode.Created;
            var deactivated = (await deactivate).StatusCode == HttpStatusCode.OK;
            Assert.True(opened || deactivated, $"round {round}: neither succeeded");
            Assert.False(opened && deactivated, $"round {round}: both succeeded");
            Assert.Equal(0, await ScalarAsync<long>(
                "SELECT count(*) FROM cash.cash_sessions s JOIN organization.registers r ON r.id = s.register_id WHERE r.status = 'INACTIVE' AND s.status IN ('OPEN', 'CLOSING')"));
        }
    }

    // ----- branch deactivation versus register creation ---------------------------------------------------------------------------

    [Fact]
    public async Task Deactivating_a_branch_while_a_register_is_created_never_leaves_an_inactive_branch_with_an_active_register()
    {
        var admin = await CreateAdminClientAsync();
        for (var round = 0; round < 12; round++)
        {
            var branch = await CreateBranchAsync(admin, $"RC{round}");
            var create = Task.Run(() => PostAsync(admin, "/api/v1/registers", new { branch_id = IdOf(branch), code = "NEW", name = "Caja nueva", ticket_prefix = $"RC{round}-" }));
            var deactivate = Task.Run(() => WithIfMatchAsync(admin, HttpMethod.Post, $"/api/v1/branches/{IdOf(branch)}/deactivate", Version(branch)));
            await Task.WhenAll(create, deactivate);

            var created = (await create).StatusCode == HttpStatusCode.Created;
            var deactivated = (await deactivate).StatusCode == HttpStatusCode.OK;
            Assert.True(created || deactivated, $"round {round}: neither succeeded");
            Assert.False(created && deactivated, $"round {round}: both succeeded");
            Assert.Equal(0, await ScalarAsync<long>(
                "SELECT count(*) FROM organization.registers r JOIN organization.branches b ON b.id = r.branch_id WHERE b.status = 'INACTIVE' AND r.status = 'ACTIVE'"));
        }
    }
}
