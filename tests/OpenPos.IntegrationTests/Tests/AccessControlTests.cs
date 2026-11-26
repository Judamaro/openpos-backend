// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using OpenPos.IntegrationTests.Infrastructure;
using OpenPos.Modules.Identity.Domain;
using OpenPos.SharedKernel;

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
        return body["permissions"]!.AsArray().Select(p => p!.GetValue<string>()).ToHashSet();
    }

    // ----- permissions of the system roles ------------------------------------------------------------------------------

    [Fact]
    public async Task The_permission_catalog_is_seeded_with_every_permission_of_Annex_A_and_its_sensitivity()
    {
        var admin = await CreateAdminClientAsync();

        var list = (await ReadAsync(await admin.GetAsync("/api/v1/permissions")))["data"]!.AsArray();

        list.Count.ShouldBe(PermissionCodes.All.Count);
        list.Select(p => p!["code"]!.GetValue<string>()).Order().ShouldBe(PermissionCodes.All.Order());
        list.Where(p => p!["is_sensitive"]!.GetValue<bool>()).Select(p => p!["code"]!.GetValue<string>()).Order().ShouldBe(PermissionCodes.Sensitive.Order());
        list.Single(p => p!["code"]!.GetValue<string>() == "sales.void")!["module"]!.GetValue<string>().ShouldBe("sales");
        list.Single(p => p!["code"]!.GetValue<string>() == "pos.catalog.read")!["module"]!.GetValue<string>().ShouldBe("catalog");
    }

    [Fact]
    public async Task System_roles_follow_Annex_A_with_their_default_limits()
    {
        var admin = await CreateAdminClientAsync();
        var roles = (await ReadAsync(await admin.GetAsync("/api/v1/roles")))["data"]!.AsArray();

        var adminRole = roles.Single(r => r!["code"]!.GetValue<string>() == "admin")!;
        adminRole["is_system"]!.GetValue<bool>().ShouldBeTrue();
        adminRole["permissions"]!.AsArray().Count.ShouldBe(PermissionCodes.All.Count);

        var supervisor = roles.Single(r => r!["code"]!.GetValue<string>() == "supervisor")!;
        supervisor["limits"]!["max_discount_percent"]!.GetValue<decimal>().ShouldBe(30m);
        supervisor["limits"]!["max_void_amount"].ShouldBeNull(); // unlimited
        var supervisorPermissions = supervisor["permissions"]!.AsArray().Select(p => p!.GetValue<string>()).ToHashSet();
        supervisorPermissions.ShouldContain("sales.void");
        supervisorPermissions.ShouldContain("settings.business.read");
        supervisorPermissions.ShouldContain("users.read");
        supervisorPermissions.ShouldContain("audit.read");
        supervisorPermissions.ShouldContain("fiscal.read");
        supervisorPermissions.ShouldContain("sync.conflicts.resolve");
        supervisorPermissions.ShouldNotContain("settings.business.update");
        supervisorPermissions.ShouldNotContain("users.create");
        supervisorPermissions.ShouldNotContain("roles.manage");
        supervisorPermissions.ShouldNotContain("customers.delete");
        supervisorPermissions.ShouldNotContain("reports.margin.read");
        supervisorPermissions.ShouldNotContain("integrations.api_keys.manage");
        supervisorPermissions.ShouldNotContain("system.backups.manage");

        var cashier = roles.Single(r => r!["code"]!.GetValue<string>() == "cajero")!;
        cashier["limits"]!["max_discount_percent"]!.GetValue<decimal>().ShouldBe(5m);
        cashier["limits"]!["max_void_amount"]!.GetValue<string>().ShouldBe("0.0000");
        cashier["permissions"]!.AsArray().Select(p => p!.GetValue<string>()).Order().ShouldBe(
        [
            "cash.movement.create", "cash.session.close", "cash.session.open", "cash.session.read_own", "cash.session.use_shared",
            "catalog.read", "customers.create", "customers.read", "inventory.read", "pos.catalog.read", "sales.create", "sales.discount.apply",
        ]);
    }

    [Fact]
    public async Task Effective_permissions_and_limits_come_from_the_database_for_each_role()
    {
        var cashier = await CreateCashierClientAsync();
        var (supervisor, _) = await CreateSupervisorClientAsync();

        var mine = await ReadAsync(await cashier.Client.GetAsync("/api/v1/me/permissions"));
        mine["permissions"]!.AsArray().Select(p => p!.GetValue<string>()).ShouldContain("sales.create");
        mine["limits"]!["max_discount_percent"]!.GetValue<decimal>().ShouldBe(5m);
        mine["branch_id"]!.GetValue<Guid>().ShouldBe(cashier.BranchId);

        var theirs = await ReadAsync(await supervisor.GetAsync("/api/v1/me/permissions"));
        theirs["limits"]!["max_discount_percent"]!.GetValue<decimal>().ShouldBe(30m);
        theirs["limits"]!["max_void_amount"].ShouldBeNull();
    }

    [Fact]
    public async Task A_cashier_gets_403_naming_the_permission_on_a_supervisor_only_endpoint()
    {
        var cashier = await CreateCashierClientAsync();
        var (supervisor, _) = await CreateSupervisorClientAsync();

        var denied = await cashier.Client.GetAsync("/api/v1/users");

        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var body = await ReadAsync(denied);
        body["code"]!.GetValue<string>().ShouldBe("FORBIDDEN");
        body["detail"]!.GetValue<string>().ShouldBe("users.read");
        (await supervisor.GetAsync("/api/v1/users")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await supervisor.PostAsJsonAsync("/api/v1/users", new { username = "nuevo", full_name = "Nuevo", password = TestPassword }, Json)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_denied_attempt_on_a_sensitive_permission_is_audited_but_a_non_sensitive_one_is_not()
    {
        var cashier = await CreateCashierClientAsync();

        (await cashier.Client.GetAsync("/api/v1/users")).StatusCode.ShouldBe(HttpStatusCode.Forbidden); // users.read is not sensitive
        (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'security.permission.denied'")).ShouldBe(0);

        var sensitive = await cashier.Client.PostAsJsonAsync("/api/v1/api-keys", new { name = "k", user_id = cashier.User.Id }, Json);
        sensitive.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ReadAsync(sensitive))["detail"]!.GetValue<string>().ShouldBe("integrations.api_keys.manage");

        (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'security.permission.denied' AND actor_id = @u", ("u", cashier.User.Id))).ShouldBe(1);
        (await ScalarAsync<string>("SELECT after::text FROM platform.audit_log WHERE action = 'security.permission.denied'"))!.ShouldContain("integrations.api_keys.manage");
        (await ScalarAsync<Guid>("SELECT terminal_id FROM platform.audit_log WHERE action = 'security.permission.denied'")).ShouldBe(cashier.TerminalId);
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
        var assign = await admin.PutAsJsonAsync($"/api/v1/users/{user.Id}/roles", new
        {
            roles = new object[] { new { role_code = "cajero", branch_id = setup.BranchId }, new { role_code = "supervisor", branch_id = otherBranch } },
        }, Json);
        assign.StatusCode.ShouldBe(HttpStatusCode.OK, await assign.Content.ReadAsStringAsync());

        var client = await LoginAsync("multi", user.Password);
        var main = await ReadAsync(await client.GetAsync($"/api/v1/me/permissions?branch_id={setup.BranchId}"));
        var second = await ReadAsync(await client.GetAsync($"/api/v1/me/permissions?branch_id={otherBranch}"));

        main["permissions"]!.AsArray().Select(p => p!.GetValue<string>()).ShouldNotContain("sales.void");
        second["permissions"]!.AsArray().Select(p => p!.GetValue<string>()).ShouldContain("sales.void");
        main["permissions"]!.AsArray().Select(p => p!.GetValue<string>()).ShouldNotContain("reports.sales.read");
        second["permissions"]!.AsArray().Select(p => p!.GetValue<string>()).ShouldContain("reports.sales.read");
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
        (await client.GetAsync("/api/v1/me/permissions")).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await admin.PutAsJsonAsync($"/api/v1/users/{user.Id}/roles", new { roles = new[] { new { role_code = "supervisor" } } }, Json)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var stale = await client.GetAsync("/api/v1/me/permissions");
        stale.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CodeOf(stale)).ShouldBe("TOKEN_STALE");

        // Refreshing gives a token with the new version and the new permissions.
        var refreshed = await ReadAsync(await Client.PostAsJsonAsync("/api/v1/auth/refresh", new { refresh_token = login["refresh_token"]!.GetValue<string>() }, Json));
        refreshed["permissions"]!.AsArray().Select(p => p!.GetValue<string>()).ShouldContain("sales.void");
        client.DefaultRequestHeaders.Authorization = new("Bearer", refreshed["access_token"]!.GetValue<string>());
        (await client.GetAsync("/api/v1/me/permissions")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ScalarAsync<int>("SELECT perm_version FROM identity.users WHERE id = @id", ("id", user.Id))).ShouldBeGreaterThan(1);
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

        var cashierRole = (await ReadAsync(await admin.GetAsync("/api/v1/roles")))["data"]!.AsArray().Single(r => r!["code"]!.GetValue<string>() == "cajero")!;
        var update = await admin.SendAsync(WithIfMatch(HttpMethod.Patch, $"/api/v1/roles/{cashierRole["id"]!.GetValue<Guid>()}", new { permissions = new[] { "sales.create", "catalog.read" } }, cashierRole["version"]!.GetValue<int>()));
        update.StatusCode.ShouldBe(HttpStatusCode.OK, await update.Content.ReadAsStringAsync());

        (await ScalarAsync<int>("SELECT perm_version FROM identity.users WHERE id = @id", ("id", a.Id))).ShouldBe(versionsBefore[a.Id] + 1);
        (await ScalarAsync<int>("SELECT perm_version FROM identity.users WHERE id = @id", ("id", b.Id))).ShouldBe(versionsBefore[b.Id] + 1);
        (await ScalarAsync<int>("SELECT perm_version FROM identity.users WHERE id = @id", ("id", other.Id))).ShouldBe(versionsBefore[other.Id]);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'role.updated'")).ShouldBe(1);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'users.role.updated'")).ShouldBe(1);

        var cashier = await LoginAsync(a.Username, a.Password);
        (await PermissionsOf(cashier)).Order().ShouldBe(["catalog.read", "sales.create"]);
    }

    // ----- users and roles rules ----------------------------------------------------------------------------------------

    [Fact]
    public async Task Usernames_are_unique_ignoring_case()
    {
        var admin = await CreateAdminClientAsync();
        (await admin.PostAsJsonAsync("/api/v1/users", new { username = "Ana", full_name = "Ana", password = TestPassword }, Json)).StatusCode.ShouldBe(HttpStatusCode.Created);

        var duplicate = await admin.PostAsJsonAsync("/api/v1/users", new { username = "ana", full_name = "Otra Ana", password = TestPassword }, Json);

        duplicate.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOf(duplicate)).ShouldBe("USERNAME_TAKEN");
        var concurrent = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => admin.PostAsJsonAsync("/api/v1/users", new { username = "dup-race", full_name = "Dup", password = TestPassword }, Json)));
        concurrent.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        concurrent.Where(r => r.StatusCode != HttpStatusCode.Created).ShouldAllBe(r => r.StatusCode == HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task System_roles_cannot_be_deleted_and_admin_cannot_be_edited_but_they_can_be_cloned()
    {
        var admin = await CreateAdminClientAsync();
        var roles = (await ReadAsync(await admin.GetAsync("/api/v1/roles")))["data"]!.AsArray();
        var adminRole = roles.Single(r => r!["code"]!.GetValue<string>() == "admin")!;
        var cashierRole = roles.Single(r => r!["code"]!.GetValue<string>() == "cajero")!;

        var edit = await admin.SendAsync(WithIfMatch(HttpMethod.Patch, $"/api/v1/roles/{adminRole["id"]!.GetValue<Guid>()}", new { name = "Super" }, adminRole["version"]!.GetValue<int>()));
        edit.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOf(edit)).ShouldBe("SYSTEM_ROLE_IMMUTABLE");

        foreach (var system in new[] { adminRole, cashierRole })
        {
            var delete = await admin.DeleteAsync($"/api/v1/roles/{system["id"]!.GetValue<Guid>()}");
            delete.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await CodeOf(delete)).ShouldBe("SYSTEM_ROLE_IMMUTABLE");
        }

        var clone = await admin.PostAsJsonAsync("/api/v1/roles", new { code = "cajero-senior", name = "Cajero senior", clone_from = "cajero" }, Json);
        clone.StatusCode.ShouldBe(HttpStatusCode.Created, await clone.Content.ReadAsStringAsync());
        var body = await ReadAsync(clone);
        body["is_system"]!.GetValue<bool>().ShouldBeFalse();
        body["permissions"]!.AsArray().Count.ShouldBe(cashierRole["permissions"]!.AsArray().Count);
        body["limits"]!["max_discount_percent"]!.GetValue<decimal>().ShouldBe(5m);

        // The clone is editable and deletable.
        var edited = await admin.SendAsync(WithIfMatch(HttpMethod.Patch, $"/api/v1/roles/{body["id"]!.GetValue<Guid>()}", new { limits = new { max_discount_percent = 10, max_void_amount = "50000" } }, body["version"]!.GetValue<int>()));
        edited.StatusCode.ShouldBe(HttpStatusCode.OK, await edited.Content.ReadAsStringAsync());
        (await ReadAsync(edited))["limits"]!["max_void_amount"]!.GetValue<string>().ShouldBe("50000.0000");
        (await admin.DeleteAsync($"/api/v1/roles/{body["id"]!.GetValue<Guid>()}")).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        var duplicate = await admin.PostAsJsonAsync("/api/v1/roles", new { code = "cajero", name = "x", permissions = Array.Empty<string>() }, Json);
        duplicate.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Creating_a_role_with_unknown_permissions_is_rejected()
    {
        var admin = await CreateAdminClientAsync();

        var response = await admin.PostAsJsonAsync("/api/v1/roles", new { code = "weird", name = "Weird", permissions = new[] { "sales.create", "made.up.permission" } }, Json);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain("made.up.permission");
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
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, $"PIN {bad}");
            (await response.Content.ReadAsStringAsync()).ShouldContain("\"field\":\"pin\"");
        }

        (await admin.PostAsJsonAsync($"/api/v1/users/{first.Id}/reset-pin", new { pin = "4827" }, Json)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var taken = await admin.PostAsJsonAsync($"/api/v1/users/{second.Id}/reset-pin", new { pin = "4827" }, Json);
        taken.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await taken.Content.ReadAsStringAsync()).ShouldContain("pin_not_allowed");
        (await admin.PostAsJsonAsync($"/api/v1/users/{second.Id}/reset-pin", new { pin = "6139" }, Json)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // The PIN is stored hashed and never returned.
        (await ScalarAsync<string>("SELECT pin_hash FROM identity.users WHERE id = @id", ("id", first.Id)))!.ShouldStartWith("$argon2id$");
        (await admin.GetStringAsync($"/api/v1/users/{first.Id}")).ShouldNotContain("argon2");
    }

    [Fact]
    public async Task User_administration_publishes_events_and_audits_every_change()
    {
        var admin = await CreateAdminClientAsync();
        var user = await CreateUserAsync("cajero", "marta");

        using var update = WithIfMatch(HttpMethod.Patch, $"/api/v1/users/{user.Id}", new { full_name = "Marta Pérez", email = "Marta@Example.com" }, 1);
        var updated = await admin.SendAsync(update);
        updated.StatusCode.ShouldBe(HttpStatusCode.OK, await updated.Content.ReadAsStringAsync());
        (await ReadAsync(updated))["email"]!.GetValue<string>().ShouldBe("marta@example.com");
        (await admin.SendAsync(WithIfMatch(HttpMethod.Patch, $"/api/v1/users/{user.Id}", new { full_name = "x" }, 1))).StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);

        (await admin.PostAsync($"/api/v1/users/{user.Id}/disable", null)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await admin.PostAsync($"/api/v1/users/{user.Id}/enable", null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        foreach (var type in new[] { "user.created", "user.updated", "user.disabled" })
        {
            (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = @t", ("t", type))).ShouldBeGreaterThanOrEqualTo(1, type);
        }

        foreach (var action in new[] { "users.user.created", "users.assignment.granted", "users.user.updated", "users.user.disabled", "users.user.enabled" })
        {
            (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = @a", ("a", action))).ShouldBeGreaterThanOrEqualTo(1, action);
        }

        // The audit trail never contains secrets.
        var audit = (await ScalarAsync<string>("SELECT string_agg(coalesce(before::text, '') || coalesce(after::text, ''), ' ') FROM platform.audit_log"))!;
        audit.ShouldNotContain("argon2");
        audit.ShouldNotContain(TestPassword);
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
        page1["data"]!.AsArray().Count.ShouldBe(2);
        var cursor = page1["next_cursor"]!.GetValue<string>();
        var page2 = await ReadAsync(await admin.GetAsync($"/api/v1/users?limit=2&cursor={cursor}"));
        page2["data"]!.AsArray().Count.ShouldBe(2);
        page1["data"]!.AsArray().Select(u => u!["id"]!.GetValue<Guid>()).Intersect(page2["data"]!.AsArray().Select(u => u!["id"]!.GetValue<Guid>())).ShouldBeEmpty();

        (await ReadAsync(await admin.GetAsync("/api/v1/users?q=bbb")))["data"]!.AsArray().Count.ShouldBe(1);
        (await ReadAsync(await admin.GetAsync("/api/v1/users?filter[status]=disabled")))["data"]!.AsArray().Count.ShouldBe(0);
    }

    // ----- LAST_ADMIN ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task The_last_active_administrator_cannot_be_disabled_or_demoted()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();

        var disable = await admin.PostAsync($"/api/v1/users/{setup.AdminUserId}/disable", null);
        disable.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOf(disable)).ShouldBe("LAST_ADMIN");

        var demote = await admin.PutAsJsonAsync($"/api/v1/users/{setup.AdminUserId}/roles", new { roles = new[] { new { role_code = "cajero" } } }, Json);
        demote.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOf(demote)).ShouldBe("LAST_ADMIN");

        // With a second administrator the first can be demoted; then the second is the last one.
        var second = await CreateUserAsync("admin", "root2");
        (await admin.PutAsJsonAsync($"/api/v1/users/{setup.AdminUserId}/roles", new { roles = new[] { new { role_code = "cajero" } } }, Json)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var secondClient = await LoginAsync(second.Username, second.Password);
        (await CodeOf(await secondClient.PostAsync($"/api/v1/users/{second.Id}/disable", null))).ShouldBe("LAST_ADMIN");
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
                first.PutAsJsonAsync($"/api/v1/users/{second.Id}/roles", new { roles = new[] { new { role_code = "cajero" } } }, Json),
                other.PutAsJsonAsync($"/api/v1/users/{setup.AdminUserId}/roles", new { roles = new[] { new { role_code = "cajero" } } }, Json),
            };
            var responses = await Task.WhenAll(tasks);

            responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1, $"round {round}");
            responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(1, $"round {round}");
            (await ScalarAsync<long>("SELECT count(DISTINCT user_id) FROM identity.user_roles WHERE role_id = @admin", ("admin", SystemRoles.AdminId))).ShouldBe(1, $"round {round}");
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

        responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(1);
        (await ScalarAsync<long>("SELECT count(*) FROM identity.users u JOIN identity.user_roles ur ON ur.user_id = u.id WHERE ur.role_id = @r AND u.status <> 'DISABLED'", ("r", SystemRoles.AdminId))).ShouldBe(1);
    }

    // ----- supervisor override ------------------------------------------------------------------------------------------

    private async Task<string> RequestOverrideAsync(HttpClient client, string supervisorUsername, string pin, string permission = "sales.void")
    {
        var response = await client.PostAsJsonAsync("/api/v1/auth/override", new { supervisor_username = supervisorUsername, pin, permission, context = new { sale_id = "S-1" } }, Json);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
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

        (await cashier.Client.SendAsync(Void(null))).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var token = await RequestOverrideAsync(cashier.Client, supervisor.Username, supervisor.Pin!);
        (await ScalarAsync<string>("SELECT token_hash FROM identity.override_tokens")).ShouldNotBe(token); // only the hash is stored

        (await cashier.Client.SendAsync(Void(token))).StatusCode.ShouldBe(HttpStatusCode.OK);

        var audit = (await ScalarAsync<long>(
            "SELECT count(*) FROM platform.audit_log WHERE action = 'security.override.used' AND actor_id = @actor AND authorized_by = @sup",
            ("actor", cashier.User.Id),
            ("sup", supervisor.Id)));
        audit.ShouldBe(1);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'security.override.granted' AND authorized_by = @sup", ("sup", supervisor.Id))).ShouldBe(1);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'override.granted'")).ShouldBe(1);

        // Single use.
        var reuse = await cashier.Client.SendAsync(Void(token));
        reuse.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CodeOf(reuse)).ShouldBe("OVERRIDE_INVALID");
    }

    [Fact]
    public async Task An_override_token_expires_after_60_seconds()
    {
        var cashier = await CreateCashierClientAsync();
        var (_, supervisor) = await CreateSupervisorClientAsync();
        var token = await RequestOverrideAsync(cashier.Client, supervisor.Username, supervisor.Pin!);

        Clock.Advance(TimeSpan.FromSeconds(61));

        var response = await cashier.Client.SendAsync(Void(token));
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CodeOf(response)).ShouldBe("OVERRIDE_INVALID");
    }

    [Fact]
    public async Task An_override_is_bound_to_its_permission_and_to_the_user_it_was_issued_to()
    {
        var cashier = await CreateCashierClientAsync();
        var (supervisorClient, supervisor) = await CreateSupervisorClientAsync();
        var other = await CreateUserAsync("cajero");
        var otherClient = await LoginAsync(other.Username, other.Password);

        var forPrice = await RequestOverrideAsync(cashier.Client, supervisor.Username, supervisor.Pin!, "sales.price.override");
        (await CodeOf(await cashier.Client.SendAsync(Void(forPrice)))).ShouldBe("OVERRIDE_INVALID"); // issued for another permission

        var forVoid = await RequestOverrideAsync(cashier.Client, supervisor.Username, supervisor.Pin!);
        (await CodeOf(await otherClient.SendAsync(Void(forVoid)))).ShouldBe("OVERRIDE_INVALID"); // someone else's token
        (await CodeOf(await cashier.Client.SendAsync(Void("garbage")))).ShouldBe("OVERRIDE_INVALID");

        // A holder of the permission needs no token, and an unused token does not matter.
        (await supervisorClient.SendAsync(Void(null))).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await cashier.Client.SendAsync(Void(forVoid))).StatusCode.ShouldBe(HttpStatusCode.OK);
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
            response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized, $"{user}/{permission}");
            (await CodeOf(response)).ShouldBe("OVERRIDE_INVALID");
        }

        // Only sensitive permissions can be overridden.
        var notSensitive = await cashier.Client.PostAsJsonAsync("/api/v1/auth/override", new { supervisor_username = supervisor.Username, pin = supervisor.Pin, permission = "users.read" }, Json);
        notSensitive.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ScalarAsync<long>("SELECT count(*) FROM identity.override_tokens")).ShouldBe(0);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'security.override.rejected'")).ShouldBe(4);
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

        last.StatusCode.ShouldBe((HttpStatusCode)429);
        (await CodeOf(last)).ShouldBe("PIN_LOCKED_ON_TERMINAL");
        (await cashier.Client.PostAsJsonAsync("/api/v1/auth/override", new { supervisor_username = supervisor.Username, pin = supervisor.Pin, permission = "sales.void" }, Json)).StatusCode.ShouldBe((HttpStatusCode)429);
    }

    // ----- API keys -----------------------------------------------------------------------------------------------------

    private async Task<(Guid UserId, Guid KeyId, string Key)> CreateServiceKeyAsync(HttpClient admin, params string[] permissions)
    {
        var role = $"svc-{Guid.NewGuid().ToString("N")[..8]}";
        (await admin.PostAsJsonAsync("/api/v1/roles", new { code = role, name = role, permissions }, Json)).StatusCode.ShouldBe(HttpStatusCode.Created);
        var user = await admin.PostAsJsonAsync("/api/v1/users", new { username = $"bot-{role}", full_name = "Integration bot", is_service_account = true, roles = new[] { new { role_code = role } } }, Json);
        user.StatusCode.ShouldBe(HttpStatusCode.Created, await user.Content.ReadAsStringAsync());
        var userId = (await ReadAsync(user))["id"]!.GetValue<Guid>();

        var key = await admin.PostAsJsonAsync("/api/v1/api-keys", new { name = "ERP", user_id = userId }, Json);
        key.StatusCode.ShouldBe(HttpStatusCode.Created, await key.Content.ReadAsStringAsync());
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

        key.ShouldStartWith($"pos_sk_{keyId:N}_");
        var client = ApiKeyClient(key);

        (await client.GetAsync("/api/v1/users")).StatusCode.ShouldBe(HttpStatusCode.OK);
        var denied = await client.GetAsync("/api/v1/roles");
        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ReadAsync(denied))["detail"]!.GetValue<string>().ShouldBe("roles.read");

        // Stored hashed, shown once, tracked.
        (await ScalarAsync<string>("SELECT secret_hash FROM identity.api_keys WHERE id = @id", ("id", keyId)))!.ShouldNotContain(key);
        (await ScalarAsync<long>("SELECT count(*) FROM identity.api_keys WHERE secret_hash = @k", ("k", key))).ShouldBe(0);
        (await ScalarAsync<DateTime?>("SELECT last_used_at FROM identity.api_keys WHERE id = @id", ("id", keyId))).ShouldNotBeNull();
        (await admin.GetStringAsync($"/api/v1/api-keys/{keyId}")).ShouldNotContain("secret");
        (await admin.GetStringAsync("/api/v1/api-keys")).ShouldNotContain(key);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'api_key.created'")).ShouldBe(1);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'integrations.api_key.created'")).ShouldBe(1);
    }

    [Fact]
    public async Task Invalid_revoked_and_expired_API_keys_are_401_with_their_own_codes()
    {
        var admin = await CreateAdminClientAsync();
        var (_, keyId, key) = await CreateServiceKeyAsync(admin, "users.read");

        var garbage = await ApiKeyClient("pos_sk_nonsense").GetAsync("/api/v1/users");
        garbage.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CodeOf(garbage)).ShouldBe("API_KEY_INVALID");
        var wrongSecret = await ApiKeyClient($"pos_sk_{keyId:N}_wrong-secret").GetAsync("/api/v1/users");
        (await CodeOf(wrongSecret)).ShouldBe("API_KEY_INVALID");

        var revoke = await admin.PostAsync($"/api/v1/api-keys/{keyId}/revoke", null);
        revoke.StatusCode.ShouldBe(HttpStatusCode.OK);
        var revoked = await ApiKeyClient(key).GetAsync("/api/v1/users");
        revoked.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CodeOf(revoked)).ShouldBe("API_KEY_REVOKED");
        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'api_key.revoked'")).ShouldBe(1);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'integrations.api_key.revoked'")).ShouldBe(1);

        var (_, _, expiring) = await CreateServiceKeyAsync(admin, "users.read");
        await ExecuteSqlAsync("UPDATE identity.api_keys SET expires_at = now() - interval '1 minute' WHERE revoked_at IS NULL");
        (await CodeOf(await ApiKeyClient(expiring).GetAsync("/api/v1/users"))).ShouldBe("API_KEY_INVALID");
    }

    [Fact]
    public async Task API_key_scopes_narrow_the_permissions_and_only_service_accounts_can_own_keys()
    {
        var admin = await CreateAdminClientAsync();
        var (userId, keyId, _) = await CreateServiceKeyAsync(admin, "users.read", "roles.read");

        using var narrow = WithIfMatch(HttpMethod.Patch, $"/api/v1/api-keys/{keyId}", new { scopes = new[] { "roles.read" } }, 1);
        (await admin.SendAsync(narrow)).StatusCode.ShouldBe(HttpStatusCode.OK);
        var created = await admin.PostAsJsonAsync("/api/v1/api-keys", new { name = "scoped", user_id = userId, scopes = new[] { "roles.read" } }, Json);
        var scopedKey = (await ReadAsync(created))["secret"]!.GetValue<string>();
        var client = ApiKeyClient(scopedKey);
        (await client.GetAsync("/api/v1/roles")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetAsync("/api/v1/users")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var human = await CreateUserAsync("cajero");
        (await admin.PostAsJsonAsync("/api/v1/api-keys", new { name = "x", user_id = human.Id }, Json)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        // Service accounts cannot sign in.
        (await Client.PostAsJsonAsync("/api/v1/auth/login", new { username = "bot-nobody", password = TestPassword }, Json)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Managing_API_keys_needs_the_sensitive_permission_that_supervisors_lack()
    {
        var (supervisor, _) = await CreateSupervisorClientAsync();

        (await supervisor.GetAsync("/api/v1/api-keys")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'security.permission.denied'")).ShouldBe(1);
    }
}
