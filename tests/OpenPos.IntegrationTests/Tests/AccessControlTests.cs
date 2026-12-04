// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CFG-02: roles, permissions per branch, perm_version, supervisor override, LAST_ADMIN, system roles.</summary>
public sealed class AccessControlTests(OpenPosFixture fixture) : ApiTestBase(fixture)
{
    private static async Task<JsonNode> ReadAsync(HttpResponseMessage response) => JsonNode.Parse(await response.Content.ReadAsStringAsync())!;

    private static async Task<string> CodeOf(HttpResponseMessage response) => (await ReadAsync(response))["code"]!.GetValue<string>();

    private static HttpRequestMessage WithIfMatch(HttpMethod method, string url, object body, int version)
    {
        var request = new HttpRequestMessage(method, url) { Content = JsonContent.Create(body, options: Json) };
        request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        return request;
    }

    private static async Task<HashSet<string>> PermissionsOf(HttpClient client)
    {
        var body = await ReadAsync(await client.GetAsync("/api/v1/me/permissions"));
        return body["permissions"]!.AsArray().Select(node => node!.GetValue<string>()).ToHashSet();
    }

    // ----- permissions of the system roles ------------------------------------------------------------------------------

    [Fact]
    public async Task The_permission_catalog_is_seeded_with_every_permission_of_Annex_A_and_its_sensitivity()
    {
        var admin = await CreateAdminClientAsync();

        var list = (await ReadAsync(await admin.GetAsync("/api/v1/permissions")))["data"]!.AsArray();

        Assert.Equal(PermissionCodes.All.Count, list.Count);
        Assert.Equal(PermissionCodes.All.Order(), list.Select(node => node!["code"]!.GetValue<string>()).Order());
        Assert.Equal(PermissionCodes.Sensitive.Order(), list.Where(node => node!["is_sensitive"]!.GetValue<bool>()).Select(node => node!["code"]!.GetValue<string>()).Order());
        Assert.Equal("sales", list.Single(node => node!["code"]!.GetValue<string>() == "sales.void")!["module"]!.GetValue<string>());
        Assert.Equal("catalog", list.Single(node => node!["code"]!.GetValue<string>() == "pos.catalog.read")!["module"]!.GetValue<string>());
    }

    [Fact]
    public async Task System_roles_follow_Annex_A_with_their_default_limits()
    {
        var admin = await CreateAdminClientAsync();
        var roles = (await ReadAsync(await admin.GetAsync("/api/v1/roles")))["data"]!.AsArray();

        var adminRole = roles.Single(node => node!["code"]!.GetValue<string>() == "admin")!;
        Assert.True(adminRole["is_system"]!.GetValue<bool>());
        Assert.Equal(PermissionCodes.All.Order(StringComparer.Ordinal), adminRole["permissions"]!.AsArray().Select(node => node!.GetValue<string>()).Order(StringComparer.Ordinal));

        var supervisor = roles.Single(node => node!["code"]!.GetValue<string>() == "supervisor")!;
        Assert.Equal(30m, supervisor["limits"]!["max_discount_percent"]!.GetValue<decimal>());
        Assert.Null(supervisor["limits"]!["max_void_amount"]); // unlimited
        var supervisorPermissions = supervisor["permissions"]!.AsArray().Select(node => node!.GetValue<string>()).ToHashSet();
        string[] annexA =
        [
            "settings.business.read",
            "users.read",
            "catalog.read", "catalog.categories.manage", "catalog.products.create", "catalog.products.update", "catalog.prices.update", "catalog.import", "catalog.export", "pos.catalog.read",
            "inventory.read", "inventory.adjust", "inventory.adjust.approve", "inventory.settings.update", "inventory.count.approve", "inventory.transfer.dispatch", "inventory.transfer.receive",
            "sales.create", "sales.price.override", "sales.discount.apply", "sales.discount.apply_above_limit", "sales.line.remove_after_print", "sales.void", "sales.void.closed_session", "sales.layaway.cancel", "sales.receipt.reprint",
            "cash.session.open", "cash.session.close", "cash.session.use_shared", "cash.session.read_own", "cash.movement.create", "cash.movement.approve", "cash.difference.approve",
            "customers.read", "customers.create", "customers.update", "customers.history.read", "customers.credit.manage", "customers.credit.payment",
            "purchasing.suppliers.read", "purchasing.suppliers.manage", "purchasing.orders.manage", "purchasing.orders.approve", "purchasing.receipts.create", "purchasing.receipts.post", "purchasing.receipts.over_receive", "purchasing.receipts.direct",
            "reports.sales.read", "reports.cash.read", "reports.dashboard.read", "reports.inventory.read", "reports.export",
            "marketing.coupons.manage",
            "fiscal.read",
            "sync.conflicts.resolve",
            "audit.read",
        ];
        Assert.Equal(annexA.Order(StringComparer.Ordinal), supervisorPermissions.Order(StringComparer.Ordinal));
        Assert.Contains("sales.void", supervisorPermissions);
        Assert.Contains("settings.business.read", supervisorPermissions);
        Assert.Contains("users.read", supervisorPermissions);
        Assert.Contains("audit.read", supervisorPermissions);
        Assert.Contains("fiscal.read", supervisorPermissions);
        Assert.Contains("sync.conflicts.resolve", supervisorPermissions);
        Assert.DoesNotContain("settings.business.update", supervisorPermissions);
        Assert.DoesNotContain("users.create", supervisorPermissions);
        Assert.DoesNotContain("roles.manage", supervisorPermissions);
        Assert.DoesNotContain("customers.delete", supervisorPermissions);
        Assert.DoesNotContain("reports.margin.read", supervisorPermissions);
        Assert.DoesNotContain("integrations.api_keys.manage", supervisorPermissions);
        Assert.DoesNotContain("system.backups.manage", supervisorPermissions);

        var cashier = roles.Single(node => node!["code"]!.GetValue<string>() == "cajero")!;
        Assert.Equal(5m, cashier["limits"]!["max_discount_percent"]!.GetValue<decimal>());
        Assert.Equal("0.0000", cashier["limits"]!["max_void_amount"]!.GetValue<string>());
        Assert.Equal(new[] { "cash.movement.create", "cash.session.close", "cash.session.open", "cash.session.read_own", "cash.session.use_shared",
            "catalog.read", "customers.create", "customers.credit.payment", "customers.read", "inventory.read", "pos.catalog.read", "sales.create", "sales.discount.apply", }, cashier["permissions"]!.AsArray().Select(node => node!.GetValue<string>()).Order());
    }

    [Fact]
    public async Task Effective_permissions_and_limits_come_from_the_database_for_each_role()
    {
        var cashier = await CreateCashierClientAsync();
        var (supervisor, _) = await CreateSupervisorClientAsync();

        var mine = await ReadAsync(await cashier.Client.GetAsync("/api/v1/me/permissions"));
        Assert.Contains("sales.create", mine["permissions"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Equal(5m, mine["limits"]!["max_discount_percent"]!.GetValue<decimal>());
        Assert.Equal(cashier.BranchId, mine["branch_id"]!.GetValue<Guid>());

        var theirs = await ReadAsync(await supervisor.GetAsync("/api/v1/me/permissions"));
        Assert.Equal(30m, theirs["limits"]!["max_discount_percent"]!.GetValue<decimal>());
        Assert.Null(theirs["limits"]!["max_void_amount"]);
    }

    [Fact]
    public async Task A_cashier_gets_403_naming_the_permission_on_a_supervisor_only_endpoint()
    {
        var cashier = await CreateCashierClientAsync();
        var (supervisor, _) = await CreateSupervisorClientAsync();

        var denied = await cashier.Client.GetAsync("/api/v1/users");

        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        var body = await ReadAsync(denied);
        Assert.Equal("FORBIDDEN", body["code"]!.GetValue<string>());
        Assert.Equal("users.read", body["detail"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.OK, (await supervisor.GetAsync("/api/v1/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await supervisor.PostAsJsonAsync("/api/v1/users", new { username = "nuevo", full_name = "Nuevo", password = TestPassword }, Json)).StatusCode);
    }

    [Fact]
    public async Task Every_denied_attempt_is_audited_with_permission_route_and_sensitivity()
    {
        var cashier = await CreateCashierClientAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.Client.GetAsync("/api/v1/users")).StatusCode); // users.read is not sensitive
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'security.permission_denied' AND after->>'permission' = 'users.read'")));
        Assert.Equal("false", await ScalarAsync<string>("SELECT after->>'is_sensitive' FROM platform.audit_log WHERE action = 'security.permission_denied' AND after->>'permission' = 'users.read'"));

        var sensitive = await cashier.Client.PostAsJsonAsync("/api/v1/api-keys", new { name = "k", user_id = cashier.User.Id }, Json);
        Assert.Equal(HttpStatusCode.Forbidden, sensitive.StatusCode);
        Assert.Equal("integrations.api_keys.manage", (await ReadAsync(sensitive))["detail"]!.GetValue<string>());

        Assert.Equal(2, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'security.permission_denied' AND actor_id = @u", ("u", cashier.User.Id))));
        Assert.Equal("true", await ScalarAsync<string>("SELECT after->>'is_sensitive' FROM platform.audit_log WHERE action = 'security.permission_denied' AND after->>'permission' = 'integrations.api_keys.manage'"));
        Assert.Equal("POST /api/v1/api-keys", await ScalarAsync<string>("SELECT after->>'route' FROM platform.audit_log WHERE action = 'security.permission_denied' AND after->>'permission' = 'integrations.api_keys.manage'"));
        Assert.Equal("FORBIDDEN", await ScalarAsync<string>("SELECT after->>'code' FROM platform.audit_log WHERE action = 'security.permission_denied' AND after->>'permission' = 'integrations.api_keys.manage'"));
        Assert.Equal(cashier.TerminalId, (await ScalarAsync<Guid>("SELECT terminal_id FROM platform.audit_log WHERE action = 'security.permission_denied' AND after->>'permission' = 'integrations.api_keys.manage'")));
    }

    [Fact]
    public async Task Roles_assigned_to_one_branch_only_grant_permissions_in_that_branch()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var otherBranch = Guid.CreateVersion7();
        await ExecuteSqlAsync(
            "INSERT INTO organization.branches (id, code, name, status, is_main, version, created_at, updated_at) VALUES (@id, 'SUC2', 'Sucursal 2', 'ACTIVE', false, 1, now(), now())",
            ("id", otherBranch));

        var user = await CreateUserAsync("cajero", "multi");
        var assign = await PutLatestAsync(admin, $"/api/v1/users/{user.Id}/roles", new
        {
            roles = new object[] { new { role_code = "cajero", branch_id = setup.BranchId }, new { role_code = "supervisor", branch_id = otherBranch } },
        }, $"/api/v1/users/{user.Id}");
        Assert.True(HttpStatusCode.OK == assign.StatusCode, await assign.Content.ReadAsStringAsync());

        var client = await LoginAsync("multi", user.Password);
        var main = await ReadAsync(await client.GetAsync($"/api/v1/me/permissions?branch_id={setup.BranchId}"));
        var second = await ReadAsync(await client.GetAsync($"/api/v1/me/permissions?branch_id={otherBranch}"));

        Assert.DoesNotContain("sales.void", main["permissions"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Contains("sales.void", second["permissions"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.DoesNotContain("reports.sales.read", main["permissions"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.Contains("reports.sales.read", second["permissions"]!.AsArray().Select(node => node!.GetValue<string>()));
    }

    // ----- perm_version / TOKEN_STALE -----------------------------------------------------------------------------------

    [Fact]
    public async Task Changing_a_role_of_a_user_makes_their_old_tokens_stale_until_they_refresh()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var user = await CreateUserAsync("cajero", "tomas");
        var login = await ReadAsync(await Client.PostAsJsonAsync("/api/v1/auth/login", new { username = "tomas", password = user.Password }, Json));
        using var client = NewClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", login["access_token"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/me/permissions")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await PutLatestAsync(admin, $"/api/v1/users/{user.Id}/roles", new { roles = new[] { new { role_code = "supervisor" } } }, $"/api/v1/users/{user.Id}")).StatusCode);

        var stale = await client.GetAsync("/api/v1/me/permissions");
        Assert.Equal(HttpStatusCode.Unauthorized, stale.StatusCode);
        Assert.Equal("TOKEN_STALE", (await CodeOf(stale)));

        // Refreshing gives a token with the new version and the new permissions.
        var refreshed = await ReadAsync(await Client.PostAsJsonAsync("/api/v1/auth/refresh", new { refresh_token = login["refresh_token"]!.GetValue<string>() }, Json));
        Assert.Contains("sales.void", refreshed["permissions"]!.AsArray().Select(node => node!.GetValue<string>()));
        client.DefaultRequestHeaders.Authorization = new("Bearer", refreshed["access_token"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/me/permissions")).StatusCode);
        Assert.True(((await ScalarAsync<int>("SELECT perm_version FROM identity.users WHERE id = @id", ("id", user.Id)))) > 1);
    }

    [Fact]
    public async Task Editing_a_role_bumps_the_perm_version_of_everyone_who_holds_it()
    {
        var admin = await CreateAdminClientAsync();
        var a = await CreateUserAsync("cajero");
        var b = await CreateUserAsync("cajero");
        var other = await CreateUserAsync("supervisor");
        var versionsBefore = new Dictionary<Guid, int>();
        foreach (var id in new[] { a.Id, b.Id, other.Id })
        {
            versionsBefore[id] = await ScalarAsync<int>("SELECT perm_version FROM identity.users WHERE id = @id", ("id", id));
        }

        var cashierRole = (await ReadAsync(await admin.GetAsync("/api/v1/roles")))["data"]!.AsArray().Single(node => node!["code"]!.GetValue<string>() == "cajero")!;
        var update = await admin.SendAsync(WithIfMatch(HttpMethod.Patch, $"/api/v1/roles/{cashierRole["id"]!.GetValue<Guid>()}", new { permissions = new[] { "sales.create", "catalog.read" } }, cashierRole["version"]!.GetValue<int>()));
        Assert.True(HttpStatusCode.OK == update.StatusCode, await update.Content.ReadAsStringAsync());

        Assert.Equal(versionsBefore[a.Id] + 1, (await ScalarAsync<int>("SELECT perm_version FROM identity.users WHERE id = @id", ("id", a.Id))));
        Assert.Equal(versionsBefore[b.Id] + 1, (await ScalarAsync<int>("SELECT perm_version FROM identity.users WHERE id = @id", ("id", b.Id))));
        Assert.Equal(versionsBefore[other.Id], (await ScalarAsync<int>("SELECT perm_version FROM identity.users WHERE id = @id", ("id", other.Id))));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'role.updated'")));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'users.role.updated'")));

        var cashier = await LoginAsync(a.Username, a.Password);
        Assert.Equal(new[] { "catalog.read", "sales.create" }, (await PermissionsOf(cashier)).Order());
    }

    // ----- users and roles rules ----------------------------------------------------------------------------------------

    [Fact]
    public async Task Usernames_are_unique_ignoring_case()
    {
        var admin = await CreateAdminClientAsync();
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/v1/users", new { username = "Ana", full_name = "Ana", password = TestPassword }, Json)).StatusCode);

        var duplicate = await admin.PostAsJsonAsync("/api/v1/users", new { username = "ana", full_name = "Otra Ana", password = TestPassword }, Json);

        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("USERNAME_TAKEN", (await CodeOf(duplicate)));
        var concurrent = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => admin.PostAsJsonAsync("/api/v1/users", new { username = "dup-race", full_name = "Dup", password = TestPassword }, Json)));
        Assert.Equal(1, concurrent.Count(httpResponse => httpResponse.StatusCode == HttpStatusCode.Created));
        Assert.True((concurrent.Where(httpResponse => httpResponse.StatusCode != HttpStatusCode.Created)).All(httpResponse => httpResponse.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task System_roles_cannot_be_deleted_and_admin_cannot_be_edited_but_they_can_be_cloned()
    {
        var admin = await CreateAdminClientAsync();
        var roles = (await ReadAsync(await admin.GetAsync("/api/v1/roles")))["data"]!.AsArray();
        var adminRole = roles.Single(node => node!["code"]!.GetValue<string>() == "admin")!;
        var cashierRole = roles.Single(node => node!["code"]!.GetValue<string>() == "cajero")!;

        var edit = await admin.SendAsync(WithIfMatch(HttpMethod.Patch, $"/api/v1/roles/{adminRole["id"]!.GetValue<Guid>()}", new { name = "Super" }, adminRole["version"]!.GetValue<int>()));
        Assert.Equal(HttpStatusCode.Conflict, edit.StatusCode);
        Assert.Equal("SYSTEM_ROLE_IMMUTABLE", (await CodeOf(edit)));

        foreach (var system in new[] { adminRole, cashierRole })
        {
            var delete = await admin.DeleteAsync($"/api/v1/roles/{system["id"]!.GetValue<Guid>()}");
            Assert.Equal(HttpStatusCode.Conflict, delete.StatusCode);
            Assert.Equal("SYSTEM_ROLE_IMMUTABLE", (await CodeOf(delete)));
        }

        var clone = await admin.PostAsJsonAsync("/api/v1/roles", new { code = "cajero-senior", name = "Cajero senior", clone_from = "cajero" }, Json);
        Assert.True(HttpStatusCode.Created == clone.StatusCode, await clone.Content.ReadAsStringAsync());
        var body = await ReadAsync(clone);
        Assert.False(body["is_system"]!.GetValue<bool>());
        Assert.Equal(cashierRole["permissions"]!.AsArray().Count, body["permissions"]!.AsArray().Count);
        Assert.Equal(5m, body["limits"]!["max_discount_percent"]!.GetValue<decimal>());

        // The clone is editable and deletable.
        var edited = await admin.SendAsync(WithIfMatch(HttpMethod.Patch, $"/api/v1/roles/{body["id"]!.GetValue<Guid>()}", new { limits = new { max_discount_percent = 10, max_void_amount = "50000" } }, body["version"]!.GetValue<int>()));
        Assert.True(HttpStatusCode.OK == edited.StatusCode, await edited.Content.ReadAsStringAsync());
        Assert.Equal("50000.0000", (await ReadAsync(edited))["limits"]!["max_void_amount"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/v1/roles/{body["id"]!.GetValue<Guid>()}")).StatusCode);

        var duplicate = await admin.PostAsJsonAsync("/api/v1/roles", new { code = "cajero", name = "x", permissions = Array.Empty<string>() }, Json);
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
    }

    [Fact]
    public async Task Creating_a_role_with_unknown_permissions_is_rejected()
    {
        var admin = await CreateAdminClientAsync();

        var response = await admin.PostAsJsonAsync("/api/v1/roles", new { code = "weird", name = "Weird", permissions = new[] { "sales.create", "made.up.permission" } }, Json);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("made.up.permission", (await response.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task Pins_must_be_4_to_6_digits_not_trivial_and_not_used_by_another_user_of_the_branch()
    {
        var admin = await CreateAdminClientAsync();
        var first = await CreateUserAsync("cajero", "uno", withPin: false);
        var second = await CreateUserAsync("cajero", "dos", withPin: false);

        foreach (var bad in new[] { "123", "1234567", "12a4", "0000", "1111", "1234", "4321", "2580", "123456", "121212" })
        {
            var response = await admin.PostAsJsonAsync($"/api/v1/users/{first.Id}/reset-pin", new { pin = bad }, Json);
            Assert.True(HttpStatusCode.BadRequest == response.StatusCode, $"PIN {bad}");
            Assert.Contains("\"field\":\"pin\"", (await response.Content.ReadAsStringAsync()));
        }

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/v1/users/{first.Id}/reset-pin", new { pin = "4827" }, Json)).StatusCode);
        var taken = await admin.PostAsJsonAsync($"/api/v1/users/{second.Id}/reset-pin", new { pin = "4827" }, Json);
        Assert.Equal(HttpStatusCode.BadRequest, taken.StatusCode);
        Assert.Contains("pin_not_allowed", (await taken.Content.ReadAsStringAsync()));
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/v1/users/{second.Id}/reset-pin", new { pin = "6139" }, Json)).StatusCode);

        // The PIN is stored hashed and never returned.
        Assert.StartsWith("$argon2id$", (await ScalarAsync<string>("SELECT pin_hash FROM identity.users WHERE id = @id", ("id", first.Id)))!);
        Assert.DoesNotContain("argon2", (await admin.GetStringAsync($"/api/v1/users/{first.Id}")));
    }

    [Fact]
    public async Task User_administration_publishes_events_and_audits_every_change()
    {
        var admin = await CreateAdminClientAsync();
        var user = await CreateUserAsync("cajero", "marta");

        using var update = WithIfMatch(HttpMethod.Patch, $"/api/v1/users/{user.Id}", new { full_name = "Marta Pérez", email = "Marta@Example.com" }, 1);
        var updated = await admin.SendAsync(update);
        Assert.True(HttpStatusCode.OK == updated.StatusCode, await updated.Content.ReadAsStringAsync());
        Assert.Equal("marta@example.com", (await ReadAsync(updated))["email"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await admin.SendAsync(WithIfMatch(HttpMethod.Patch, $"/api/v1/users/{user.Id}", new { full_name = "x" }, 1))).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/v1/users/{user.Id}/disable", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/v1/users/{user.Id}/enable", null)).StatusCode);

        foreach (var type in new[] { "user.created", "user.updated", "user.disabled" })
        {
            Assert.True(((await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = @t", ("t", type)))) >= 1, type);
        }

        foreach (var action in new[] { "users.user.created", "users.assignment.granted", "users.user.updated", "users.user.disabled", "users.user.enabled" })
        {
            Assert.True(((await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = @a", ("a", action)))) >= 1, action);
        }

        // The audit trail never contains secrets.
        var audit = (await ScalarAsync<string>("SELECT string_agg(coalesce(before::text, '') || coalesce(after::text, ''), ' ') FROM platform.audit_log"))!;
        Assert.DoesNotContain("argon2", audit);
        Assert.DoesNotContain(TestPassword, audit);
    }

    [Fact]
    public async Task Listing_users_paginates_by_cursor_and_filters()
    {
        var admin = await CreateAdminClientAsync();
        foreach (var name in new[] { "aaa-user", "bbb-user", "ccc-user" })
        {
            await CreateUserAsync("cajero", name);
        }

        var page1 = await ReadAsync(await admin.GetAsync("/api/v1/users?limit=2"));
        Assert.Equal(2, page1["data"]!.AsArray().Count);
        var cursor = page1["next_cursor"]!.GetValue<string>();
        var page2 = await ReadAsync(await admin.GetAsync($"/api/v1/users?limit=2&cursor={cursor}"));
        Assert.Equal(2, page2["data"]!.AsArray().Count);
        Assert.Empty(page1["data"]!.AsArray().Select(node => node!["id"]!.GetValue<Guid>()).Intersect(page2["data"]!.AsArray().Select(node => node!["id"]!.GetValue<Guid>())));

        Assert.Single((await ReadAsync(await admin.GetAsync("/api/v1/users?q=bbb")))["data"]!.AsArray());
        Assert.Empty((await ReadAsync(await admin.GetAsync("/api/v1/users?filter[status]=disabled")))["data"]!.AsArray());
    }

    // ----- LAST_ADMIN ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_last_active_administrator_cannot_be_disabled_or_demoted()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();

        var disable = await admin.PostAsync($"/api/v1/users/{setup.AdminUserId}/disable", null);
        Assert.Equal(HttpStatusCode.Conflict, disable.StatusCode);
        Assert.Equal("LAST_ADMIN", (await CodeOf(disable)));

        var demote = await PutLatestAsync(admin, $"/api/v1/users/{setup.AdminUserId}/roles", new { roles = new[] { new { role_code = "cajero" } } }, $"/api/v1/users/{setup.AdminUserId}");
        Assert.Equal(HttpStatusCode.Conflict, demote.StatusCode);
        Assert.Equal("LAST_ADMIN", (await CodeOf(demote)));

        // With a second administrator the first can be demoted; then the second is the last one.
        var second = await CreateUserAsync("admin", "root2");
        Assert.Equal(HttpStatusCode.OK, (await PutLatestAsync(admin, $"/api/v1/users/{setup.AdminUserId}/roles", new { roles = new[] { new { role_code = "cajero" } } }, $"/api/v1/users/{setup.AdminUserId}")).StatusCode);
        var secondClient = await LoginAsync(second.Username, second.Password);
        Assert.Equal("LAST_ADMIN", (await CodeOf(await secondClient.PostAsync($"/api/v1/users/{second.Id}/disable", null))));
    }

    [Fact]
    public async Task Two_admins_demoting_each_other_at_the_same_time_leave_exactly_one_administrator()
    {
        var setup = await CompleteSetupAsync();
        var second = await CreateUserAsync("admin", "root2");
        var first = await LoginAsync(setup.AdminUsername, setup.AdminPassword);
        var other = await LoginAsync(second.Username, second.Password);

        for (var round = 0; round < 3; round++)
        {
            await ExecuteSqlAsync("DELETE FROM identity.user_roles WHERE role_id = @admin", ("admin", SystemRoles.AdminId));
            foreach (var id in new[] { setup.AdminUserId, second.Id })
            {
                await ExecuteSqlAsync("INSERT INTO identity.user_roles (id, user_id, role_id, branch_id) VALUES (@id, @u, @r, NULL)", ("id", Guid.CreateVersion7()), ("u", id), ("r", SystemRoles.AdminId));
                await ExecuteSqlAsync("UPDATE identity.users SET perm_version = perm_version + 1 WHERE id = @u", ("u", id));
            }

            // Re-issue the tokens so they are not stale.
            first = await LoginAsync(setup.AdminUsername, setup.AdminPassword);
            other = await LoginAsync(second.Username, second.Password);

            var tasks = new[]
            {
                PutLatestAsync(first, $"/api/v1/users/{second.Id}/roles", new { roles = new[] { new { role_code = "cajero" } } }, $"/api/v1/users/{second.Id}"),
                PutLatestAsync(other, $"/api/v1/users/{setup.AdminUserId}/roles", new { roles = new[] { new { role_code = "cajero" } } }, $"/api/v1/users/{setup.AdminUserId}"),
            };
            var responses = await Task.WhenAll(tasks);

            Assert.True(1 == (responses.Count(httpResponse => httpResponse.StatusCode == HttpStatusCode.OK)), $"round {round}");
            Assert.True(1 == (responses.Count(httpResponse => httpResponse.StatusCode == HttpStatusCode.Conflict)), $"round {round}");
            Assert.True(1 == ((await ScalarAsync<long>("SELECT count(DISTINCT user_id) FROM identity.user_roles WHERE role_id = @admin", ("admin", SystemRoles.AdminId)))), $"round {round}");
        }
    }

    [Fact]
    public async Task Two_admins_disabling_each_other_at_the_same_time_leave_exactly_one_active_administrator()
    {
        var setup = await CompleteSetupAsync();
        var second = await CreateUserAsync("admin", "root2");
        var first = await LoginAsync(setup.AdminUsername, setup.AdminPassword);
        var other = await LoginAsync(second.Username, second.Password);

        var responses = await Task.WhenAll(
            first.PostAsync($"/api/v1/users/{second.Id}/disable", null),
            other.PostAsync($"/api/v1/users/{setup.AdminUserId}/disable", null));

        Assert.Equal(1, responses.Count(httpResponse => httpResponse.StatusCode == HttpStatusCode.OK));
        Assert.Equal(1, responses.Count(httpResponse => httpResponse.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM identity.users u JOIN identity.user_roles ur ON ur.user_id = u.id WHERE ur.role_id = @r AND u.status <> 'DISABLED'", ("r", SystemRoles.AdminId))));
    }

    // ----- supervisor override ------------------------------------------------------------------------------------------

    private async Task<string> RequestOverrideAsync(HttpClient client, string supervisorUsername, string pin, string permission = "sales.void")
    {
        var response = await client.PostAsJsonAsync("/api/v1/auth/override", new { supervisor_username = supervisorUsername, pin, permission, context = new { sale_id = "S-1" } }, Json);
        Assert.True(HttpStatusCode.OK == response.StatusCode, await response.Content.ReadAsStringAsync());
        return (await ReadAsync(response))["override_token"]!.GetValue<string>();
    }

    private static HttpRequestMessage Void(string? overrideToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/_probe/sensitive");
        if (overrideToken is not null)
        {
            request.Headers.Add("X-Override-Token", overrideToken);
        }

        return request;
    }

    [Fact]
    public async Task A_supervisor_override_lets_a_cashier_do_a_sensitive_action_once_and_the_audit_names_both()
    {
        var cashier = await CreateCashierClientAsync();
        var (_, supervisor) = await CreateSupervisorClientAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await cashier.Client.SendAsync(Void(null))).StatusCode);

        var token = await RequestOverrideAsync(cashier.Client, supervisor.Username, supervisor.Pin!);
        Assert.NotEqual(token, (await ScalarAsync<string>("SELECT token_hash FROM identity.override_tokens"))); // only the hash is stored

        Assert.Equal(HttpStatusCode.OK, (await cashier.Client.SendAsync(Void(token))).StatusCode);

        var audit = (await ScalarAsync<long>(
            "SELECT count(*) FROM platform.audit_log WHERE action = 'security.override.used' AND actor_id = @actor AND authorized_by = @sup",
            ("actor", cashier.User.Id),
            ("sup", supervisor.Id)));
        Assert.Equal(1, audit);
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'security.override.granted' AND authorized_by = @sup", ("sup", supervisor.Id))));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'override.granted'")));

        // Single use.
        var reuse = await cashier.Client.SendAsync(Void(token));
        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);
        Assert.Equal("OVERRIDE_INVALID", (await CodeOf(reuse)));
    }

    [Fact]
    public async Task An_override_token_expires_after_60_seconds()
    {
        var cashier = await CreateCashierClientAsync();
        var (_, supervisor) = await CreateSupervisorClientAsync();
        var token = await RequestOverrideAsync(cashier.Client, supervisor.Username, supervisor.Pin!);

        Clock.Advance(TimeSpan.FromSeconds(61));

        var response = await cashier.Client.SendAsync(Void(token));
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("OVERRIDE_INVALID", (await CodeOf(response)));
    }

    [Fact]
    public async Task An_override_is_bound_to_its_permission_and_to_the_user_it_was_issued_to()
    {
        var cashier = await CreateCashierClientAsync();
        var (supervisorClient, supervisor) = await CreateSupervisorClientAsync();
        var other = await CreateUserAsync("cajero");
        var otherClient = await LoginAsync(other.Username, other.Password);

        var forPrice = await RequestOverrideAsync(cashier.Client, supervisor.Username, supervisor.Pin!, "sales.price.override");
        Assert.Equal("OVERRIDE_INVALID", (await CodeOf(await cashier.Client.SendAsync(Void(forPrice))))); // issued for another permission

        var forVoid = await RequestOverrideAsync(cashier.Client, supervisor.Username, supervisor.Pin!);
        Assert.Equal("OVERRIDE_INVALID", (await CodeOf(await otherClient.SendAsync(Void(forVoid))))); // someone else's token
        Assert.Equal("OVERRIDE_INVALID", (await CodeOf(await cashier.Client.SendAsync(Void("garbage")))));

        // A holder of the permission needs no token, and an unused token does not matter.
        Assert.Equal(HttpStatusCode.OK, (await supervisorClient.SendAsync(Void(null))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await cashier.Client.SendAsync(Void(forVoid))).StatusCode);
    }

    [Fact]
    public async Task The_supervisor_must_hold_the_permission_and_know_the_PIN()
    {
        var cashier = await CreateCashierClientAsync();
        var (_, supervisor) = await CreateSupervisorClientAsync();
        var otherCashier = await CreateUserAsync("cajero");

        // Wrong PIN, a cashier as "supervisor", and a permission the supervisor lacks (backups are admin-only).
        foreach (var (user, pin, permission) in new[]
        {
            (supervisor.Username, "5827", "sales.void"),
            (otherCashier.Username, otherCashier.Pin!, "sales.void"),
            (supervisor.Username, supervisor.Pin!, "system.backups.manage"),
            ("ghost", "4827", "sales.void"),
        })
        {
            var response = await cashier.Client.PostAsJsonAsync("/api/v1/auth/override", new { supervisor_username = user, pin, permission }, Json);
            Assert.True(HttpStatusCode.Unauthorized == response.StatusCode, $"{user}/{permission}");
            Assert.Equal("OVERRIDE_INVALID", (await CodeOf(response)));
        }

        // Only sensitive permissions can be overridden.
        var notSensitive = await cashier.Client.PostAsJsonAsync("/api/v1/auth/override", new { supervisor_username = supervisor.Username, pin = supervisor.Pin, permission = "users.read" }, Json);
        Assert.Equal(HttpStatusCode.BadRequest, notSensitive.StatusCode);
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM identity.override_tokens")));
        Assert.Equal(4, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'security.override.rejected'")));
    }

    [Fact]
    public async Task Wrong_supervisor_PINs_count_towards_the_terminal_PIN_lockout()
    {
        var cashier = await CreateCashierClientAsync();
        var (_, supervisor) = await CreateSupervisorClientAsync();

        HttpResponseMessage last = null!;
        for (var i = 0; i < 5; i++)
        {
            last = await cashier.Client.PostAsJsonAsync("/api/v1/auth/override", new { supervisor_username = supervisor.Username, pin = "5827", permission = "sales.void" }, Json);
        }

        Assert.Equal((HttpStatusCode)429, last.StatusCode);
        Assert.Equal("PIN_LOCKED_ON_TERMINAL", (await CodeOf(last)));
        Assert.Equal((HttpStatusCode)429, (await cashier.Client.PostAsJsonAsync("/api/v1/auth/override", new { supervisor_username = supervisor.Username, pin = supervisor.Pin, permission = "sales.void" }, Json)).StatusCode);
    }

    // ----- API keys -----------------------------------------------------------------------------------------------------

    private async Task<(Guid UserId, Guid KeyId, string Key)> CreateServiceKeyAsync(HttpClient admin, params string[] permissions)
    {
        var role = $"svc-{Guid.NewGuid().ToString("N")[..8]}";
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/v1/roles", new { code = role, name = role, permissions }, Json)).StatusCode);
        var user = await admin.PostAsJsonAsync("/api/v1/users", new { username = $"bot-{role}", full_name = "Integration bot", is_service_account = true, roles = new[] { new { role_code = role } } }, Json);
        Assert.True(HttpStatusCode.Created == user.StatusCode, await user.Content.ReadAsStringAsync());
        var userId = (await ReadAsync(user))["id"]!.GetValue<Guid>();

        var key = await admin.PostAsJsonAsync("/api/v1/api-keys", new { name = "ERP", user_id = userId }, Json);
        Assert.True(HttpStatusCode.Created == key.StatusCode, await key.Content.ReadAsStringAsync());
        var body = await ReadAsync(key);
        return (userId, body["key"]!["id"]!.GetValue<Guid>(), body["secret"]!.GetValue<string>());
    }

    private HttpClient ApiKeyClient(string key)
    {
        var client = NewClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", key);
        return client;
    }

    [Fact]
    public async Task An_API_key_acts_with_the_permissions_of_its_service_user_and_gets_403_on_the_rest()
    {
        var admin = await CreateAdminClientAsync();
        var (_, keyId, key) = await CreateServiceKeyAsync(admin, "users.read");

        Assert.StartsWith($"pos_sk_{keyId:N}_", key);
        var client = ApiKeyClient(key);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/users")).StatusCode);
        var denied = await client.GetAsync("/api/v1/roles");
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal("roles.read", (await ReadAsync(denied))["detail"]!.GetValue<string>());

        // Stored hashed, shown once, tracked.
        Assert.DoesNotContain(key, (await ScalarAsync<string>("SELECT secret_hash FROM identity.api_keys WHERE id = @id", ("id", keyId)))!);
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM identity.api_keys WHERE secret_hash = @k", ("k", key))));
        Assert.NotNull((await ScalarAsync<DateTime?>("SELECT last_used_at FROM identity.api_keys WHERE id = @id", ("id", keyId))));
        Assert.DoesNotContain("secret", (await admin.GetStringAsync($"/api/v1/api-keys/{keyId}")));
        Assert.DoesNotContain(key, (await admin.GetStringAsync("/api/v1/api-keys")));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'api_key.created'")));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'integrations.api_key.created'")));
    }

    [Fact]
    public async Task Invalid_revoked_and_expired_API_keys_are_401_with_their_own_codes()
    {
        var admin = await CreateAdminClientAsync();
        var (_, keyId, key) = await CreateServiceKeyAsync(admin, "users.read");

        var garbage = await ApiKeyClient("pos_sk_nonsense").GetAsync("/api/v1/users");
        Assert.Equal(HttpStatusCode.Unauthorized, garbage.StatusCode);
        Assert.Equal("API_KEY_INVALID", (await CodeOf(garbage)));
        var wrongSecret = await ApiKeyClient($"pos_sk_{keyId:N}_wrong-secret").GetAsync("/api/v1/users");
        Assert.Equal("API_KEY_INVALID", (await CodeOf(wrongSecret)));

        var revoke = await admin.PostAsync($"/api/v1/api-keys/{keyId}/revoke", null);
        Assert.Equal(HttpStatusCode.OK, revoke.StatusCode);
        var revoked = await ApiKeyClient(key).GetAsync("/api/v1/users");
        Assert.Equal(HttpStatusCode.Unauthorized, revoked.StatusCode);
        Assert.Equal("API_KEY_REVOKED", (await CodeOf(revoked)));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'api_key.revoked'")));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'integrations.api_key.revoked'")));

        var (_, _, expiring) = await CreateServiceKeyAsync(admin, "users.read");
        await ExecuteSqlAsync("UPDATE identity.api_keys SET expires_at = now() - interval '1 minute' WHERE revoked_at IS NULL");
        Assert.Equal("API_KEY_INVALID", (await CodeOf(await ApiKeyClient(expiring).GetAsync("/api/v1/users"))));
    }

    [Fact]
    public async Task API_key_scopes_narrow_the_permissions_and_only_service_accounts_can_own_keys()
    {
        var admin = await CreateAdminClientAsync();
        var (userId, keyId, _) = await CreateServiceKeyAsync(admin, "users.read", "roles.read");

        using var narrow = WithIfMatch(HttpMethod.Patch, $"/api/v1/api-keys/{keyId}", new { scopes = new[] { "roles.read" } }, 1);
        Assert.Equal(HttpStatusCode.OK, (await admin.SendAsync(narrow)).StatusCode);
        var created = await admin.PostAsJsonAsync("/api/v1/api-keys", new { name = "scoped", user_id = userId, scopes = new[] { "roles.read" } }, Json);
        var scopedKey = (await ReadAsync(created))["secret"]!.GetValue<string>();
        var client = ApiKeyClient(scopedKey);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/roles")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/users")).StatusCode);

        var human = await CreateUserAsync("cajero");
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/v1/api-keys", new { name = "x", user_id = human.Id }, Json)).StatusCode);
        // Service accounts cannot sign in.
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client.PostAsJsonAsync("/api/v1/auth/login", new { username = "bot-nobody", password = TestPassword }, Json)).StatusCode);
    }

    [Fact]
    public async Task Managing_API_keys_needs_the_sensitive_permission_that_supervisors_lack()
    {
        var (supervisor, _) = await CreateSupervisorClientAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await supervisor.GetAsync("/api/v1/api-keys")).StatusCode);
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'security.permission_denied'")));
    }
}
