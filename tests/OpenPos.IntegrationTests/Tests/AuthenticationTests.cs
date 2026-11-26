// SPDX-License-Identifier: AGPL-3.0-or-later
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using OpenPos.Application.Abstractions.Security;
using OpenPos.IntegrationTests.Infrastructure;

namespace OpenPos.IntegrationTests.Tests;

/// <summary>CFG-03 and SEG-03: login, refresh rotation, PIN login, lockouts, password policy.</summary>
public sealed class AuthenticationTests(OpenPosFixture fixture) : ApiTestBase(fixture)
{
    private static async Task<JsonNode> ReadAsync(HttpResponseMessage response) => JsonNode.Parse(await response.Content.ReadAsStringAsync())!;

    private static async Task<string> CodeOf(HttpResponseMessage response) => (await ReadAsync(response))["code"]!.GetValue<string>();

    private Task<HttpResponseMessage> LoginRawAsync(string username, string password, string? deviceToken = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new { username, password }, options: Json) };
        if (deviceToken is not null)
        {
            request.Headers.Add("X-Device-Token", deviceToken);
        }

        return Client.SendAsync(request);
    }

    private Task<HttpResponseMessage> PinLoginRawAsync(string? deviceToken, string username, string pin)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/pin-login") { Content = JsonContent.Create(new { username, pin }, options: Json) };
        if (deviceToken is not null)
        {
            request.Headers.Add("X-Device-Token", deviceToken);
        }

        return Client.SendAsync(request);
    }

    private Task<HttpResponseMessage> RefreshAsync(string refreshToken) =>
        Client.PostAsJsonAsync("/api/v1/auth/refresh", new { refresh_token = refreshToken }, Json);

    private async Task<(string Access, string Refresh)> LoginTokensAsync(string username, string password)
    {
        var response = await LoginRawAsync(username, password);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var body = await ReadAsync(response);
        return (body["access_token"]!.GetValue<string>(), body["refresh_token"]!.GetValue<string>());
    }

    // ----- login --------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Login_returns_a_15_minute_token_without_permissions_inside_and_the_permission_list_in_the_body()
    {
        var setup = await CompleteSetupAsync();

        var response = await LoginRawAsync(setup.AdminUsername, setup.AdminPassword);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await ReadAsync(response);
        body["expires_in"]!.GetValue<int>().ShouldBe(900);
        body["token_type"]!.GetValue<string>().ShouldBe("Bearer");
        body["user"]!["username"]!.GetValue<string>().ShouldBe("admin");
        body["user"]!.AsObject().ContainsKey("password_hash").ShouldBeFalse();
        body["permissions"]!.AsArray().Count.ShouldBe(OpenPos.SharedKernel.PermissionCodes.All.Count);
        body["branch_id"]!.GetValue<Guid>().ShouldBe(setup.BranchId); // web sessions work in the main branch

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(body["access_token"]!.GetValue<string>());
        jwt.Claims.Select(c => c.Type).ShouldContain("sub");
        jwt.Claims.Select(c => c.Type).ShouldContain("branch_id");
        jwt.Claims.Select(c => c.Type).ShouldContain("session_id");
        jwt.Claims.Select(c => c.Type).ShouldContain("perm_version");
        jwt.Claims.Select(c => c.Type).ShouldNotContain("perm");
        (jwt.ValidTo - jwt.ValidFrom).ShouldBe(TimeSpan.FromMinutes(15));

        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'auth.login_succeeded'")).ShouldBe(1);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'auth.login.succeeded'")).ShouldBe(1);
    }

    [Fact]
    public async Task Unknown_users_and_wrong_passwords_get_the_same_answer()
    {
        var setup = await CompleteSetupAsync();

        var wrongPassword = await LoginRawAsync(setup.AdminUsername, "definitely-not-the-password");
        var unknownUser = await LoginRawAsync("nobody-here", "definitely-not-the-password");

        wrongPassword.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        unknownUser.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var a = await ReadAsync(wrongPassword);
        var b = await ReadAsync(unknownUser);
        a["code"]!.GetValue<string>().ShouldBe("INVALID_CREDENTIALS");
        b["code"]!.GetValue<string>().ShouldBe("INVALID_CREDENTIALS");
        a["title"]!.GetValue<string>().ShouldBe(b["title"]!.GetValue<string>());
        a["detail"]?.GetValue<string>().ShouldBe(b["detail"]?.GetValue<string>());

        // Both failures are audited and published.
        (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'auth.login.failed'")).ShouldBe(2);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'auth.login_failed'")).ShouldBe(2);
    }

    [Fact]
    public async Task Username_is_case_insensitive_and_a_disabled_user_cannot_sign_in()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var user = await CreateUserAsync("supervisor", "Maria.Lopez");
        user.Username.ShouldBe("Maria.Lopez");

        (await LoginRawAsync("MARIA.LOPEZ", user.Password)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ScalarAsync<string>("SELECT username FROM identity.users WHERE id = @id", ("id", user.Id))).ShouldBe("maria.lopez");

        var (access, _) = await LoginTokensAsync("maria.lopez", user.Password);
        (await admin.PostAsync($"/api/v1/users/{user.Id}/disable", null)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var response = await LoginRawAsync("maria.lopez", user.Password);
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CodeOf(response)).ShouldBe("INVALID_CREDENTIALS");

        // Tokens issued before are dead too.
        using var old = NewClient();
        old.DefaultRequestHeaders.Authorization = new("Bearer", access);
        (await old.GetAsync("/api/v1/me/permissions")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        setup.ShouldNotBeNull();
    }

    [Fact]
    public async Task A_hash_made_with_weaker_argon2_parameters_is_upgraded_on_login()
    {
        var setup = await CompleteSetupAsync();
        var weak = new PasswordHasherFactory(Services).CreateWeak().Hash(setup.AdminPassword);
        await ExecuteSqlAsync("UPDATE identity.users SET password_hash = @h WHERE id = @id", ("h", weak), ("id", setup.AdminUserId));

        (await LoginRawAsync(setup.AdminUsername, setup.AdminPassword)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var stored = (await ScalarAsync<string>("SELECT password_hash FROM identity.users WHERE id = @id", ("id", setup.AdminUserId)))!;
        stored.ShouldStartWith("$argon2id$v=19$m=19456,t=2,p=1$");
        Services.GetRequiredService<IPasswordHasher>().Verify(setup.AdminPassword, stored).ShouldBeTrue();
    }

    // ----- refresh ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Refresh_rotates_the_token_and_a_reused_token_revokes_the_whole_family()
    {
        var setup = await CompleteSetupAsync();
        var (_, refresh1) = await LoginTokensAsync(setup.AdminUsername, setup.AdminPassword);

        var first = await RefreshAsync(refresh1);
        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        var second = await ReadAsync(first);
        var refresh2 = second["refresh_token"]!.GetValue<string>();
        refresh2.ShouldNotBe(refresh1);

        // The new access token works.
        using var client = NewClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", second["access_token"]!.GetValue<string>());
        (await client.GetAsync("/api/v1/me/permissions")).StatusCode.ShouldBe(HttpStatusCode.OK);

        // Replaying the first token is theft: REFRESH_REUSED, family revoked, event published.
        var reuse = await RefreshAsync(refresh1);
        reuse.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CodeOf(reuse)).ShouldBe("REFRESH_REUSED");
        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'auth.token_reuse_detected'")).ShouldBe(1);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'auth.token.reuse_detected'")).ShouldBe(1);

        // The legitimate holder of the newest token is thrown out as well, and so is its access token.
        (await RefreshAsync(refresh2)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await client.GetAsync("/api/v1/me/permissions")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await ScalarAsync<long>("SELECT count(*) FROM identity.auth_sessions WHERE revoked_at IS NULL")).ShouldBe(0);
    }

    [Fact]
    public async Task Concurrent_uses_of_the_same_refresh_token_never_fork_the_session()
    {
        var setup = await CompleteSetupAsync();
        var (_, refresh) = await LoginTokensAsync(setup.AdminUsername, setup.AdminPassword);

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => RefreshAsync(refresh)));

        responses.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBeLessThanOrEqualTo(1);
        (await ScalarAsync<long>("SELECT count(*) FROM identity.auth_sessions WHERE used_at IS NULL AND revoked_at IS NULL")).ShouldBeLessThanOrEqualTo(1);
    }

    [Fact]
    public async Task Refresh_tokens_live_7_days_on_the_web_and_12_hours_on_a_terminal()
    {
        var setup = await CompleteSetupAsync();
        var (_, webRefresh) = await LoginTokensAsync(setup.AdminUsername, setup.AdminPassword);
        var cashier = await CreateCashierClientAsync();

        var web = await ScalarAsync<double>("SELECT extract(epoch FROM (expires_at - created_at))::float8 FROM identity.auth_sessions WHERE terminal_id IS NULL AND user_id = @u ORDER BY created_at DESC LIMIT 1", ("u", setup.AdminUserId));
        var terminal = await ScalarAsync<double>("SELECT extract(epoch FROM (expires_at - created_at))::float8 FROM identity.auth_sessions WHERE terminal_id = @t", ("t", cashier.TerminalId));
        web.ShouldBe(TimeSpan.FromDays(7).TotalSeconds, 1);
        terminal.ShouldBe(TimeSpan.FromHours(12).TotalSeconds, 1);

        // An expired refresh token is refused.
        Clock.Advance(TimeSpan.FromDays(7) + TimeSpan.FromMinutes(1));
        (await RefreshAsync(webRefresh)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logout_revokes_the_session()
    {
        var admin = await CreateAdminClientAsync();
        var (access, refresh) = await LoginTokensAsync("admin", TestPassword);
        using var client = NewClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", access);

        (await client.PostAsync("/api/v1/auth/logout", null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await client.GetAsync("/api/v1/me/permissions")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await RefreshAsync(refresh)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await admin.GetAsync("/api/v1/me/permissions")).StatusCode.ShouldBe(HttpStatusCode.OK); // another session of the same user is unaffected
    }

    // ----- PIN login ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Pin_login_without_a_device_token_is_401_PIN_NOT_ALLOWED_ON_DEVICE()
    {
        await CompleteSetupAsync();
        var user = await CreateUserAsync("cajero");

        var response = await PinLoginRawAsync(null, user.Username, user.Pin!);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await CodeOf(response)).ShouldBe("PIN_NOT_ALLOWED_ON_DEVICE");
        (await CodeOf(await PinLoginRawAsync("a-token-nobody-issued", user.Username, user.Pin!))).ShouldBe("PIN_NOT_ALLOWED_ON_DEVICE");
    }

    [Fact]
    public async Task Pin_login_on_a_paired_terminal_creates_a_terminal_session()
    {
        var setup = await CompleteSetupAsync();
        var user = await CreateUserAsync("cajero");

        var response = await PinLoginRawAsync(setup.DeviceToken, user.Username, user.Pin!);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var body = await ReadAsync(response);
        body["terminal_id"]!.GetValue<Guid>().ShouldBe(setup.TerminalId);
        body["register_id"]!.GetValue<Guid>().ShouldBe(setup.RegisterId);
        body["branch_id"]!.GetValue<Guid>().ShouldBe(setup.BranchId);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(body["access_token"]!.GetValue<string>());
        jwt.Claims.Single(c => c.Type == "terminal_id").Value.ShouldBe(setup.TerminalId.ToString());
        jwt.Claims.Single(c => c.Type == "register_id").Value.ShouldBe(setup.RegisterId.ToString());
        body["permissions"]!.AsArray().Select(p => p!.GetValue<string>()).ShouldContain("sales.create");
        body["permissions"]!.AsArray().Select(p => p!.GetValue<string>()).ShouldNotContain("sales.void");

        // A wrong PIN is the generic error.
        (await CodeOf(await PinLoginRawAsync(setup.DeviceToken, user.Username, "5827"))).ShouldBe("INVALID_CREDENTIALS");
        // Users without a PIN, and unknown users, cannot use PIN login.
        var noPin = await CreateUserAsync("cajero", withPin: false);
        (await CodeOf(await PinLoginRawAsync(setup.DeviceToken, noPin.Username, "4827"))).ShouldBe("INVALID_CREDENTIALS");
        (await CodeOf(await PinLoginRawAsync(setup.DeviceToken, "ghost", "4827"))).ShouldBe("INVALID_CREDENTIALS");
    }

    [Fact]
    public async Task Five_wrong_PINs_on_a_terminal_lock_the_PIN_for_five_minutes()
    {
        var setup = await CompleteSetupAsync();
        var user = await CreateUserAsync("cajero");

        for (var i = 0; i < 4; i++)
        {
            (await CodeOf(await PinLoginRawAsync(setup.DeviceToken, user.Username, "5827"))).ShouldBe("INVALID_CREDENTIALS");
        }

        var fifth = await PinLoginRawAsync(setup.DeviceToken, user.Username, "5827");
        fifth.StatusCode.ShouldBe((HttpStatusCode)429);
        (await CodeOf(fifth)).ShouldBe("PIN_LOCKED_ON_TERMINAL");
        int.Parse(fifth.Headers.GetValues("Retry-After").Single()).ShouldBeInRange(290, 300);

        // Locked: even the right PIN is refused, with Retry-After.
        var locked = await PinLoginRawAsync(setup.DeviceToken, user.Username, user.Pin!);
        locked.StatusCode.ShouldBe((HttpStatusCode)429);
        locked.Headers.Contains("Retry-After").ShouldBeTrue();

        // Password login still works (the terminal "demands the password").
        (await LoginRawAsync(user.Username, user.Password, setup.DeviceToken)).StatusCode.ShouldBe(HttpStatusCode.OK);

        Clock.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(5));
        (await PinLoginRawAsync(setup.DeviceToken, user.Username, user.Pin!)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_cashier_list_of_a_terminal_never_exposes_hashes()
    {
        var setup = await CompleteSetupAsync();
        var withPin = await CreateUserAsync("cajero", "ana");
        await CreateUserAsync("cajero", "sin-pin", withPin: false);

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/terminals/current/cashiers");
        request.Headers.Add("X-Device-Token", setup.DeviceToken);
        var response = await Client.SendAsync(request);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var raw = await response.Content.ReadAsStringAsync();
        raw.ShouldNotContain("hash");
        raw.ShouldNotContain("argon2");
        var cashiers = JsonNode.Parse(raw)!["data"]!.AsArray();
        cashiers.Select(c => c!["username"]!.GetValue<string>()).ShouldContain("ana");
        cashiers.Select(c => c!["username"]!.GetValue<string>()).ShouldNotContain("sin-pin");
        cashiers[0]!.AsObject().Select(p => p.Key).Order().ShouldBe(["avatar_url", "full_name", "id", "username"]);
        withPin.ShouldNotBeNull();
    }

    // ----- lockout ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Five_failures_lock_the_account_progressively_15_then_30_minutes()
    {
        var setup = await CompleteSetupAsync();
        var user = await CreateUserAsync("supervisor", "carlos");

        for (var i = 0; i < 4; i++)
        {
            (await CodeOf(await LoginRawAsync("carlos", "wrong-password-1"))).ShouldBe("INVALID_CREDENTIALS");
        }

        var fifth = await LoginRawAsync("carlos", "wrong-password-1");
        fifth.StatusCode.ShouldBe((HttpStatusCode)423);
        var body = await ReadAsync(fifth);
        body["code"]!.GetValue<string>().ShouldBe("ACCOUNT_LOCKED");
        var lockedUntil = body["locked_until"]!.GetValue<DateTimeOffset>();
        (lockedUntil - DateTimeOffset.UtcNow).ShouldBeInRange(TimeSpan.FromMinutes(14), TimeSpan.FromMinutes(15.1));
        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'auth.account_locked'")).ShouldBe(1);

        // While locked even the right password is refused.
        var stillLocked = await LoginRawAsync("carlos", user.Password);
        stillLocked.StatusCode.ShouldBe((HttpStatusCode)423);
        stillLocked.Headers.Contains("Retry-After").ShouldBeTrue();

        // After 16 minutes the lock is over, but another round of failures doubles it to 30 minutes.
        Clock.Advance(TimeSpan.FromMinutes(16));
        for (var i = 0; i < 4; i++)
        {
            (await CodeOf(await LoginRawAsync("carlos", "wrong-password-1"))).ShouldBe("INVALID_CREDENTIALS");
        }

        var second = await LoginRawAsync("carlos", "wrong-password-1");
        second.StatusCode.ShouldBe((HttpStatusCode)423);
        var secondUntil = (await ReadAsync(second))["locked_until"]!.GetValue<DateTimeOffset>();
        (secondUntil - Clock.UtcNow).ShouldBeInRange(TimeSpan.FromMinutes(29), TimeSpan.FromMinutes(30.1));

        Clock.Advance(TimeSpan.FromMinutes(20));
        (await LoginRawAsync("carlos", user.Password)).StatusCode.ShouldBe((HttpStatusCode)423);
        Clock.Advance(TimeSpan.FromMinutes(11));
        (await LoginRawAsync("carlos", user.Password)).StatusCode.ShouldBe(HttpStatusCode.OK);
        setup.ShouldNotBeNull();
    }

    [Fact]
    public async Task An_administrator_can_unlock_an_account()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var user = await CreateUserAsync("supervisor", "elena");
        for (var i = 0; i < 5; i++)
        {
            await LoginRawAsync("elena", "wrong-password-1");
        }

        (await LoginRawAsync("elena", user.Password)).StatusCode.ShouldBe((HttpStatusCode)423);

        var unlock = await admin.PostAsync($"/api/v1/users/{user.Id}/unlock", null);

        unlock.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await LoginRawAsync("elena", user.Password)).StatusCode.ShouldBe(HttpStatusCode.OK);

        // The unlock also resets the failure count: one more failure does not lock again.
        (await CodeOf(await LoginRawAsync("elena", "wrong-password-1"))).ShouldBe("INVALID_CREDENTIALS");
    }

    [Fact]
    public async Task Twenty_failures_from_one_IP_block_password_login_from_that_IP()
    {
        var setup = await CompleteSetupAsync();

        for (var i = 0; i < 20; i++)
        {
            (await LoginRawAsync($"ghost{i}", "wrong-password-1")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        var blocked = await LoginRawAsync(setup.AdminUsername, setup.AdminPassword);
        blocked.StatusCode.ShouldBe((HttpStatusCode)429);
        (await CodeOf(blocked)).ShouldBe("RATE_LIMITED");
        blocked.Headers.Contains("Retry-After").ShouldBeTrue();

        Clock.Advance(TimeSpan.FromMinutes(16));
        (await LoginRawAsync(setup.AdminUsername, setup.AdminPassword)).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    // ----- password policy ----------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("short1", "PASSWORD_TOO_SHORT")]
    [InlineData("1234567890", "PASSWORD_COMPROMISED")]
    [InlineData("Password123456", "PASSWORD_COMPROMISED")]
    [InlineData("xx-julian-9983-xx", "PASSWORD_CONTAINS_USERNAME")]
    [InlineData("la-tienda-2049-azul", "PASSWORD_CONTAINS_USERNAME")] // the trade name
    [InlineData("My-TIENDA-de-Prueba-SAS-1", "PASSWORD_CONTAINS_USERNAME")] // the legal name, ignoring case and separators
    public async Task Creating_a_user_applies_the_password_policy(string password, string expectedCode)
    {
        var admin = await CreateAdminClientAsync();

        var response = await admin.PostAsJsonAsync("/api/v1/users", new { username = "julian", full_name = "Julian", password, roles = new[] { new { role_code = "cajero" } } }, Json);

        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, await response.Content.ReadAsStringAsync());
        (await CodeOf(response)).ShouldBe(expectedCode);
        (await ScalarAsync<long>("SELECT count(*) FROM identity.users WHERE username = 'julian'")).ShouldBe(0);
    }

    [Fact]
    public async Task Long_unicode_passphrases_without_composition_rules_are_accepted()
    {
        var admin = await CreateAdminClientAsync();

        var response = await admin.PostAsJsonAsync("/api/v1/users", new { username = "pedro", full_name = "Pedro", password = "contraseña-más-larga-ñandú-2049", roles = new[] { new { role_code = "cajero" } } }, Json);

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        (await LoginRawAsync("pedro", "contraseña-más-larga-ñandú-2049")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Changing_the_own_password_checks_the_current_one_applies_the_policy_and_revokes_other_sessions()
    {
        var setup = await CompleteSetupAsync();
        var (access, refresh) = await LoginTokensAsync(setup.AdminUsername, setup.AdminPassword);
        var (otherAccess, _) = await LoginTokensAsync(setup.AdminUsername, setup.AdminPassword);
        using var client = NewClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", access);
        using var other = NewClient();
        other.DefaultRequestHeaders.Authorization = new("Bearer", otherAccess);

        (await client.PostAsJsonAsync("/api/v1/me/password", new { current = "wrong-current-password", @new = "Another-Quartz-Phrase-77" }, Json)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var weak = await client.PostAsJsonAsync("/api/v1/me/password", new { current = setup.AdminPassword, @new = "12345678901" }, Json);
        weak.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await CodeOf(weak)).ShouldBe("PASSWORD_COMPROMISED");

        var ok = await client.PostAsJsonAsync("/api/v1/me/password", new { current = setup.AdminPassword, @new = "Another-Quartz-Phrase-77" }, Json);
        ok.StatusCode.ShouldBe(HttpStatusCode.NoContent, await ok.Content.ReadAsStringAsync());

        (await LoginRawAsync(setup.AdminUsername, setup.AdminPassword)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await LoginRawAsync(setup.AdminUsername, "Another-Quartz-Phrase-77")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await client.GetAsync("/api/v1/me/permissions")).StatusCode.ShouldBe(HttpStatusCode.OK); // the session that changed it stays
        (await other.GetAsync("/api/v1/me/permissions")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'auth.password_changed'")).ShouldBe(1);
        refresh.ShouldNotBeNull();
    }

    [Fact]
    public async Task After_an_administrator_resets_the_password_the_user_must_change_it_before_doing_anything_else()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var user = await CreateUserAsync("supervisor", "lucia");

        var reset = await admin.PostAsJsonAsync($"/api/v1/users/{user.Id}/reset-password", new { }, Json);
        reset.StatusCode.ShouldBe(HttpStatusCode.OK, await reset.Content.ReadAsStringAsync());
        var temporary = (await ReadAsync(reset))["temporary_password"]!.GetValue<string>();
        temporary.Length.ShouldBeGreaterThanOrEqualTo(16);

        var client = await LoginAsync("lucia", temporary);
        var blocked = await client.GetAsync("/api/v1/users");
        blocked.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ReadAsync(blocked))["detail"]!.GetValue<string>().ShouldBe("PASSWORD_CHANGE_REQUIRED");
        (await client.GetAsync("/api/v1/me/permissions")).StatusCode.ShouldBe(HttpStatusCode.OK);

        (await client.PostAsJsonAsync("/api/v1/me/password", new { current = temporary, @new = "Fresh-Walnut-Passphrase-31" }, Json)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var again = await LoginAsync("lucia", "Fresh-Walnut-Passphrase-31");
        (await again.GetAsync("/api/v1/users")).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ScalarAsync<bool>("SELECT must_change_password FROM identity.users WHERE id = @id", ("id", user.Id))).ShouldBeFalse();
    }

    [Fact]
    public async Task Security_settings_change_the_minimum_length_and_the_lockout_threshold()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var current = await admin.GetAsync("/api/v1/settings/security");
        current.StatusCode.ShouldBe(HttpStatusCode.OK);
        current.Headers.ETag!.Tag.ShouldBe("\"1\"");
        (await ReadAsync(current))["lockout_threshold"]!.GetValue<int>().ShouldBe(5);

        using var update = new HttpRequestMessage(HttpMethod.Put, "/api/v1/settings/security")
        {
            Content = JsonContent.Create(new { min_length = 14, lockout_threshold = 3, lockout_window_minutes = 15, lockout_duration_minutes = 15, require_2fa_for_admins = false }, options: Json),
        };
        update.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
        (await admin.SendAsync(update)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var tooShort = await admin.PostAsJsonAsync("/api/v1/users", new { username = "usr1", full_name = "U", password = "Twelve-chars!", roles = new[] { new { role_code = "cajero" } } }, Json);
        (await tooShort.Content.ReadAsStringAsync()).ShouldContain("PASSWORD_TOO_SHORT");

        var user = await CreateUserAsync("cajero", "usr2");
        await LoginRawAsync("usr2", "wrong-password-1");
        await LoginRawAsync("usr2", "wrong-password-1");
        (await LoginRawAsync("usr2", "wrong-password-1")).StatusCode.ShouldBe((HttpStatusCode)423); // the third failure now locks
        user.ShouldNotBeNull();

        // A stale If-Match is refused.
        using var stale = new HttpRequestMessage(HttpMethod.Put, "/api/v1/settings/security")
        {
            Content = JsonContent.Create(new { min_length = 12, lockout_threshold = 3, lockout_window_minutes = 15, lockout_duration_minutes = 15, require_2fa_for_admins = false }, options: Json),
        };
        stale.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
        (await admin.SendAsync(stale)).StatusCode.ShouldBe(HttpStatusCode.PreconditionFailed);
    }

    private sealed class PasswordHasherFactory(IServiceProvider services)
    {
        public IPasswordHasher CreateWeak() =>
            new OpenPos.Infrastructure.Security.PasswordHasher(Microsoft.Extensions.Options.Options.Create(new OpenPos.Infrastructure.Options.PasswordHashingOptions { MemoryKiB = 8, Iterations = 1, Parallelism = 1 }));

        public IServiceProvider Services { get; } = services;
    }
}
