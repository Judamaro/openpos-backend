// SPDX-License-Identifier: AGPL-3.0-or-later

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
        Assert.True(HttpStatusCode.OK == response.StatusCode, await response.Content.ReadAsStringAsync());
        var body = await ReadAsync(response);
        return (body["access_token"]!.GetValue<string>(), body["refresh_token"]!.GetValue<string>());
    }

    // ----- login --------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Login_returns_a_15_minute_token_without_permissions_inside_and_the_permission_list_in_the_body()
    {
        var setup = await CompleteSetupAsync();

        var response = await LoginRawAsync(setup.AdminUsername, setup.AdminPassword);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await ReadAsync(response);
        Assert.Equal(900, body["expires_in"]!.GetValue<int>());
        Assert.Equal("Bearer", body["token_type"]!.GetValue<string>());
        Assert.Equal("admin", body["user"]!["username"]!.GetValue<string>());
        Assert.False(body["user"]!.AsObject().ContainsKey("password_hash"));
        Assert.Equal(OpenPos.SharedKernel.PermissionCodes.All.Count, body["permissions"]!.AsArray().Count);
        Assert.Equal(setup.BranchId, body["branch_id"]!.GetValue<Guid>()); // web sessions work in the main branch

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(body["access_token"]!.GetValue<string>());
        Assert.Contains("sub", jwt.Claims.Select(claim => claim.Type));
        Assert.Contains("branch_id", jwt.Claims.Select(claim => claim.Type));
        Assert.Contains("session_id", jwt.Claims.Select(claim => claim.Type));
        Assert.Contains("perm_version", jwt.Claims.Select(claim => claim.Type));
        Assert.DoesNotContain("perm", jwt.Claims.Select(claim => claim.Type));
        Assert.Equal(TimeSpan.FromMinutes(15), (jwt.ValidTo - jwt.ValidFrom));

        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'auth.login_succeeded'")));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'auth.login.succeeded'")));
    }

    [Fact]
    public async Task Unknown_users_and_wrong_passwords_get_the_same_answer()
    {
        var setup = await CompleteSetupAsync();

        var wrongPassword = await LoginRawAsync(setup.AdminUsername, "definitely-not-the-password");
        var unknownUser = await LoginRawAsync("nobody-here", "definitely-not-the-password");

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownUser.StatusCode);
        var a = await ReadAsync(wrongPassword);
        var b = await ReadAsync(unknownUser);
        Assert.Equal("INVALID_CREDENTIALS", a["code"]!.GetValue<string>());
        Assert.Equal("INVALID_CREDENTIALS", b["code"]!.GetValue<string>());
        Assert.Equal(b["title"]!.GetValue<string>(), a["title"]!.GetValue<string>());
        Assert.Equal(b["detail"]?.GetValue<string>(), a["detail"]?.GetValue<string>());

        // Both failures are audited and published.
        Assert.Equal(2, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'auth.login.failed'")));
        Assert.Equal(2, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'auth.login_failed'")));
    }

    [Fact]
    public async Task Username_is_case_insensitive_and_a_disabled_user_cannot_sign_in()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var user = await CreateUserAsync("supervisor", "Maria.Lopez");
        Assert.Equal("Maria.Lopez", user.Username);

        Assert.Equal(HttpStatusCode.OK, (await LoginRawAsync("MARIA.LOPEZ", user.Password)).StatusCode);
        Assert.Equal("maria.lopez", (await ScalarAsync<string>("SELECT username FROM identity.users WHERE id = @id", ("id", user.Id))));

        var (access, _) = await LoginTokensAsync("maria.lopez", user.Password);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync($"/api/v1/users/{user.Id}/disable", null)).StatusCode);

        var response = await LoginRawAsync("maria.lopez", user.Password);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("INVALID_CREDENTIALS", (await CodeOf(response)));

        // Tokens issued before are dead too.
        using var old = NewClient();
        old.DefaultRequestHeaders.Authorization = new("Bearer", access);
        Assert.Equal(HttpStatusCode.Unauthorized, (await old.GetAsync("/api/v1/me/permissions")).StatusCode);
        Assert.NotNull(setup);
    }

    [Fact]
    public async Task A_hash_made_with_weaker_argon2_parameters_is_upgraded_on_login()
    {
        var setup = await CompleteSetupAsync();
        var weak = new PasswordHasherFactory(Services).CreateWeak().Hash(setup.AdminPassword);
        await ExecuteSqlAsync("UPDATE identity.users SET password_hash = @h WHERE id = @id", ("h", weak), ("id", setup.AdminUserId));

        Assert.Equal(HttpStatusCode.OK, (await LoginRawAsync(setup.AdminUsername, setup.AdminPassword)).StatusCode);

        var stored = (await ScalarAsync<string>("SELECT password_hash FROM identity.users WHERE id = @id", ("id", setup.AdminUserId)))!;
        Assert.StartsWith("$argon2id$v=19$m=19456,t=2,p=1$", stored);
        Assert.True(Services.GetRequiredService<IPasswordHasher>().Verify(setup.AdminPassword, stored));
    }

    // ----- refresh ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Refresh_rotates_the_token_and_a_reused_token_revokes_the_whole_family()
    {
        var setup = await CompleteSetupAsync();
        var (_, refresh1) = await LoginTokensAsync(setup.AdminUsername, setup.AdminPassword);

        var first = await RefreshAsync(refresh1);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var second = await ReadAsync(first);
        var refresh2 = second["refresh_token"]!.GetValue<string>();
        Assert.NotEqual(refresh1, refresh2);

        // The new access token works.
        using var client = NewClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", second["access_token"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/me/permissions")).StatusCode);

        // Replaying the first token is theft: REFRESH_REUSED, family revoked, event published.
        var reuse = await RefreshAsync(refresh1);
        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);
        Assert.Equal("REFRESH_REUSED", (await CodeOf(reuse)));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'auth.token_reuse_detected'")));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'auth.token.reuse_detected'")));

        // The legitimate holder of the newest token is thrown out as well, and so is its access token.
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(refresh2)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/me/permissions")).StatusCode);
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM identity.auth_sessions WHERE revoked_at IS NULL")));
    }

    [Fact]
    public async Task Concurrent_uses_of_the_same_refresh_token_never_fork_the_session()
    {
        var setup = await CompleteSetupAsync();
        var (_, refresh) = await LoginTokensAsync(setup.AdminUsername, setup.AdminPassword);

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => RefreshAsync(refresh)));

        Assert.True((responses.Count(httpResponse => httpResponse.StatusCode == HttpStatusCode.OK)) <= 1);
        Assert.True(((await ScalarAsync<long>("SELECT count(*) FROM identity.auth_sessions WHERE used_at IS NULL AND revoked_at IS NULL"))) <= 1);
    }

    [Fact]
    public async Task Refresh_tokens_live_7_days_on_the_web_and_12_hours_on_a_terminal()
    {
        var setup = await CompleteSetupAsync();
        var (_, webRefresh) = await LoginTokensAsync(setup.AdminUsername, setup.AdminPassword);
        var cashier = await CreateCashierClientAsync();

        var web = await ScalarAsync<double>("SELECT extract(epoch FROM (expires_at - created_at))::float8 FROM identity.auth_sessions WHERE terminal_id IS NULL AND user_id = @u ORDER BY created_at DESC LIMIT 1", ("u", setup.AdminUserId));
        var terminal = await ScalarAsync<double>("SELECT extract(epoch FROM (expires_at - created_at))::float8 FROM identity.auth_sessions WHERE terminal_id = @t", ("t", cashier.TerminalId));
        Assert.Equal(TimeSpan.FromDays(7).TotalSeconds, web, 1);
        Assert.Equal(TimeSpan.FromHours(12).TotalSeconds, terminal, 1);

        // An expired refresh token is refused.
        Clock.Advance(TimeSpan.FromDays(7) + TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(webRefresh)).StatusCode);
    }

    [Fact]
    public async Task Logout_revokes_the_session()
    {
        var admin = await CreateAdminClientAsync();
        var (access, refresh) = await LoginTokensAsync("admin", TestPassword);
        using var client = NewClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", access);

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/v1/auth/logout", null)).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/v1/me/permissions")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await RefreshAsync(refresh)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/v1/me/permissions")).StatusCode); // another session of the same user is unaffected
    }

    // ----- PIN login ----------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Pin_login_without_a_device_token_is_401_PIN_NOT_ALLOWED_ON_DEVICE()
    {
        await CompleteSetupAsync();
        var user = await CreateUserAsync("cajero");

        var response = await PinLoginRawAsync(null, user.Username, user.Pin!);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("PIN_NOT_ALLOWED_ON_DEVICE", (await CodeOf(response)));
        Assert.Equal("PIN_NOT_ALLOWED_ON_DEVICE", (await CodeOf(await PinLoginRawAsync("a-token-nobody-issued", user.Username, user.Pin!))));
    }

    [Fact]
    public async Task Pin_login_on_a_paired_terminal_creates_a_terminal_session()
    {
        var setup = await CompleteSetupAsync();
        var user = await CreateUserAsync("cajero");

        var response = await PinLoginRawAsync(setup.DeviceToken, user.Username, user.Pin!);

        Assert.True(HttpStatusCode.OK == response.StatusCode, await response.Content.ReadAsStringAsync());
        var body = await ReadAsync(response);
        Assert.Equal(setup.TerminalId, body["terminal_id"]!.GetValue<Guid>());
        Assert.Equal(setup.RegisterId, body["register_id"]!.GetValue<Guid>());
        Assert.Equal(setup.BranchId, body["branch_id"]!.GetValue<Guid>());
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(body["access_token"]!.GetValue<string>());
        Assert.Equal(setup.TerminalId.ToString(), jwt.Claims.Single(claim => claim.Type == "terminal_id").Value);
        Assert.Equal(setup.RegisterId.ToString(), jwt.Claims.Single(claim => claim.Type == "register_id").Value);
        Assert.Contains("sales.create", body["permissions"]!.AsArray().Select(node => node!.GetValue<string>()));
        Assert.DoesNotContain("sales.void", body["permissions"]!.AsArray().Select(node => node!.GetValue<string>()));

        // A wrong PIN is the generic error.
        Assert.Equal("INVALID_CREDENTIALS", (await CodeOf(await PinLoginRawAsync(setup.DeviceToken, user.Username, "5827"))));
        // Users without a PIN, and unknown users, cannot use PIN login.
        var noPin = await CreateUserAsync("cajero", withPin: false);
        Assert.Equal("INVALID_CREDENTIALS", (await CodeOf(await PinLoginRawAsync(setup.DeviceToken, noPin.Username, "4827"))));
        Assert.Equal("INVALID_CREDENTIALS", (await CodeOf(await PinLoginRawAsync(setup.DeviceToken, "ghost", "4827"))));
    }

    [Fact]
    public async Task Five_wrong_PINs_on_a_terminal_lock_the_PIN_for_five_minutes()
    {
        var setup = await CompleteSetupAsync();
        var user = await CreateUserAsync("cajero");

        for (var i = 0; i < 4; i++)
        {
            Assert.Equal("INVALID_CREDENTIALS", (await CodeOf(await PinLoginRawAsync(setup.DeviceToken, user.Username, "5827"))));
        }

        var fifth = await PinLoginRawAsync(setup.DeviceToken, user.Username, "5827");
        Assert.Equal((HttpStatusCode)429, fifth.StatusCode);
        Assert.Equal("PIN_LOCKED_ON_TERMINAL", (await CodeOf(fifth)));
        Assert.InRange(int.Parse(fifth.Headers.GetValues("Retry-After").Single()), 290, 300);

        // Locked: even the right PIN is refused, with Retry-After.
        var locked = await PinLoginRawAsync(setup.DeviceToken, user.Username, user.Pin!);
        Assert.Equal((HttpStatusCode)429, locked.StatusCode);
        Assert.True(locked.Headers.Contains("Retry-After"));

        // Password login still works (the terminal "demands the password").
        Assert.Equal(HttpStatusCode.OK, (await LoginRawAsync(user.Username, user.Password, setup.DeviceToken)).StatusCode);

        Clock.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(5));
        Assert.Equal(HttpStatusCode.OK, (await PinLoginRawAsync(setup.DeviceToken, user.Username, user.Pin!)).StatusCode);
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

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var raw = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("hash", raw);
        Assert.DoesNotContain("argon2", raw);
        var cashiers = JsonNode.Parse(raw)!["data"]!.AsArray();
        Assert.Contains("ana", cashiers.Select(node => node!["username"]!.GetValue<string>()));
        Assert.DoesNotContain("sin-pin", cashiers.Select(node => node!["username"]!.GetValue<string>()));
        Assert.Equal(new[] { "avatar_url", "full_name", "id", "username" }, cashiers[0]!.AsObject().Select(property => property.Key).Order());
        Assert.NotNull(withPin);
    }

    // ----- lockout ------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Five_failures_lock_the_account_progressively_15_then_30_minutes()
    {
        var setup = await CompleteSetupAsync();
        var user = await CreateUserAsync("supervisor", "carlos");

        for (var i = 0; i < 4; i++)
        {
            Assert.Equal("INVALID_CREDENTIALS", (await CodeOf(await LoginRawAsync("carlos", "wrong-password-1"))));
        }

        var fifth = await LoginRawAsync("carlos", "wrong-password-1");
        Assert.Equal((HttpStatusCode)423, fifth.StatusCode);
        var body = await ReadAsync(fifth);
        Assert.Equal("ACCOUNT_LOCKED", body["code"]!.GetValue<string>());
        var lockedUntil = body["locked_until"]!.GetValue<DateTimeOffset>();
        Assert.InRange((lockedUntil - DateTimeOffset.UtcNow), TimeSpan.FromMinutes(14), TimeSpan.FromMinutes(15.1));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'auth.account_locked'")));

        // While locked even the right password is refused.
        var stillLocked = await LoginRawAsync("carlos", user.Password);
        Assert.Equal((HttpStatusCode)423, stillLocked.StatusCode);
        Assert.True(stillLocked.Headers.Contains("Retry-After"));

        // After 16 minutes the lock is over, but another round of failures doubles it to 30 minutes.
        Clock.Advance(TimeSpan.FromMinutes(16));
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal("INVALID_CREDENTIALS", (await CodeOf(await LoginRawAsync("carlos", "wrong-password-1"))));
        }

        var second = await LoginRawAsync("carlos", "wrong-password-1");
        Assert.Equal((HttpStatusCode)423, second.StatusCode);
        var secondUntil = (await ReadAsync(second))["locked_until"]!.GetValue<DateTimeOffset>();
        Assert.InRange((secondUntil - Clock.UtcNow), TimeSpan.FromMinutes(29), TimeSpan.FromMinutes(30.1));

        Clock.Advance(TimeSpan.FromMinutes(20));
        Assert.Equal((HttpStatusCode)423, (await LoginRawAsync("carlos", user.Password)).StatusCode);
        Clock.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal(HttpStatusCode.OK, (await LoginRawAsync("carlos", user.Password)).StatusCode);
        Assert.NotNull(setup);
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

        Assert.Equal((HttpStatusCode)423, (await LoginRawAsync("elena", user.Password)).StatusCode);

        var unlock = await admin.PostAsync($"/api/v1/users/{user.Id}/unlock", null);

        Assert.Equal(HttpStatusCode.OK, unlock.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginRawAsync("elena", user.Password)).StatusCode);

        // The unlock also resets the failure count: one more failure does not lock again.
        Assert.Equal("INVALID_CREDENTIALS", (await CodeOf(await LoginRawAsync("elena", "wrong-password-1"))));
    }

    [Fact]
    public async Task Twenty_failures_from_one_IP_block_password_login_from_that_IP()
    {
        var setup = await CompleteSetupAsync();

        for (var i = 0; i < 20; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await LoginRawAsync($"ghost{i}", "wrong-password-1")).StatusCode);
        }

        var blocked = await LoginRawAsync(setup.AdminUsername, setup.AdminPassword);
        Assert.Equal((HttpStatusCode)429, blocked.StatusCode);
        Assert.Equal("RATE_LIMITED", (await CodeOf(blocked)));
        Assert.True(blocked.Headers.Contains("Retry-After"));

        Clock.Advance(TimeSpan.FromMinutes(16));
        Assert.Equal(HttpStatusCode.OK, (await LoginRawAsync(setup.AdminUsername, setup.AdminPassword)).StatusCode);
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

        Assert.True(HttpStatusCode.UnprocessableEntity == response.StatusCode, await response.Content.ReadAsStringAsync());
        Assert.Equal(expectedCode, (await CodeOf(response)));
        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM identity.users WHERE username = 'julian'")));
    }

    [Fact]
    public async Task Long_unicode_passphrases_without_composition_rules_are_accepted()
    {
        var admin = await CreateAdminClientAsync();

        var response = await admin.PostAsJsonAsync("/api/v1/users", new { username = "pedro", full_name = "Pedro", password = "contraseña-más-larga-ñandú-2049", roles = new[] { new { role_code = "cajero" } } }, Json);

        Assert.True(HttpStatusCode.Created == response.StatusCode, await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, (await LoginRawAsync("pedro", "contraseña-más-larga-ñandú-2049")).StatusCode);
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

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/v1/me/password", new { current = "wrong-current-password", @new = "Another-Quartz-Phrase-77" }, Json)).StatusCode);
        var weak = await client.PostAsJsonAsync("/api/v1/me/password", new { current = setup.AdminPassword, @new = "12345678901" }, Json);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, weak.StatusCode);
        Assert.Equal("PASSWORD_COMPROMISED", (await CodeOf(weak)));

        var ok = await client.PostAsJsonAsync("/api/v1/me/password", new { current = setup.AdminPassword, @new = "Another-Quartz-Phrase-77" }, Json);
        Assert.True(HttpStatusCode.NoContent == ok.StatusCode, await ok.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginRawAsync(setup.AdminUsername, setup.AdminPassword)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await LoginRawAsync(setup.AdminUsername, "Another-Quartz-Phrase-77")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/me/permissions")).StatusCode); // the session that changed it stays
        Assert.Equal(HttpStatusCode.Unauthorized, (await other.GetAsync("/api/v1/me/permissions")).StatusCode);
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'auth.password_changed'")));
        Assert.NotNull(refresh);
    }

    [Fact]
    public async Task After_an_administrator_resets_the_password_the_user_must_change_it_before_doing_anything_else()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var user = await CreateUserAsync("supervisor", "lucia");

        var reset = await admin.PostAsJsonAsync($"/api/v1/users/{user.Id}/reset-password", new { }, Json);
        Assert.True(HttpStatusCode.OK == reset.StatusCode, await reset.Content.ReadAsStringAsync());
        var temporary = (await ReadAsync(reset))["temporary_password"]!.GetValue<string>();
        Assert.True(temporary.Length >= 16);

        var client = await LoginAsync("lucia", temporary);
        var blocked = await client.GetAsync("/api/v1/users");
        Assert.Equal(HttpStatusCode.Forbidden, blocked.StatusCode);
        Assert.Equal("PASSWORD_CHANGE_REQUIRED", (await ReadAsync(blocked))["detail"]!.GetValue<string>());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/me/permissions")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsJsonAsync("/api/v1/me/password", new { current = temporary, @new = "Fresh-Walnut-Passphrase-31" }, Json)).StatusCode);
        var again = await LoginAsync("lucia", "Fresh-Walnut-Passphrase-31");
        Assert.Equal(HttpStatusCode.OK, (await again.GetAsync("/api/v1/users")).StatusCode);
        Assert.False((await ScalarAsync<bool>("SELECT must_change_password FROM identity.users WHERE id = @id", ("id", user.Id))));
    }

    [Fact]
    public async Task Security_settings_change_the_minimum_length_and_the_lockout_threshold()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var current = await admin.GetAsync("/api/v1/settings/security");
        Assert.Equal(HttpStatusCode.OK, current.StatusCode);
        Assert.Equal("\"1\"", current.Headers.ETag!.Tag);
        Assert.Equal(5, (await ReadAsync(current))["lockout_threshold"]!.GetValue<int>());

        using var update = new HttpRequestMessage(HttpMethod.Put, "/api/v1/settings/security")
        {
            Content = JsonContent.Create(new { min_length = 14, lockout_threshold = 3, lockout_window_minutes = 15, lockout_duration_minutes = 15, require_2fa_for_admins = false }, options: Json),
        };
        update.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
        Assert.Equal(HttpStatusCode.OK, (await admin.SendAsync(update)).StatusCode);

        var tooShort = await admin.PostAsJsonAsync("/api/v1/users", new { username = "usr1", full_name = "U", password = "Twelve-chars!", roles = new[] { new { role_code = "cajero" } } }, Json);
        Assert.Contains("PASSWORD_TOO_SHORT", (await tooShort.Content.ReadAsStringAsync()));

        var user = await CreateUserAsync("cajero", "usr2");
        await LoginRawAsync("usr2", "wrong-password-1");
        await LoginRawAsync("usr2", "wrong-password-1");
        Assert.Equal((HttpStatusCode)423, (await LoginRawAsync("usr2", "wrong-password-1")).StatusCode); // the third failure now locks
        Assert.NotNull(user);

        // A stale If-Match is refused.
        using var stale = new HttpRequestMessage(HttpMethod.Put, "/api/v1/settings/security")
        {
            Content = JsonContent.Create(new { min_length = 12, lockout_threshold = 3, lockout_window_minutes = 15, lockout_duration_minutes = 15, require_2fa_for_admins = false }, options: Json),
        };
        stale.Headers.TryAddWithoutValidation("If-Match", "\"1\"");
        Assert.Equal(HttpStatusCode.PreconditionFailed, (await admin.SendAsync(stale)).StatusCode);
    }

    private sealed class PasswordHasherFactory(IServiceProvider services)
    {
        public IPasswordHasher CreateWeak() =>
            new OpenPos.Infrastructure.Security.PasswordHasher(Microsoft.Extensions.Options.Options.Create(new OpenPos.Infrastructure.Options.PasswordHashingOptions { MemoryKiB = 8, Iterations = 1, Parallelism = 1 }));

        public IServiceProvider Services { get; } = services;
    }
}
