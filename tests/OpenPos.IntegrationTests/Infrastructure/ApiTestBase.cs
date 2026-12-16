// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Infrastructure;

/// <summary>What <see cref="ApiTestBase.CompleteSetupAsync"/> created: the business, the administrator, the main branch and the default terminal.</summary>
public sealed record SetupInfo(string AdminUsername, string AdminPassword, Guid AdminUserId, Guid BranchId, Guid RegisterId, Guid TerminalId, string DeviceToken);

/// <summary>A user created through the API by a test helper.</summary>
public sealed record TestUser(Guid Id, string Username, string Password, string? Pin, string RoleCode);

/// <summary>A cashier signed in on a paired terminal: the client already carries the bearer token and <c>X-Device-Token</c>.</summary>
public sealed record CashierSession(HttpClient Client, TestUser User, Guid TerminalId, string DeviceToken, Guid BranchId, Guid RegisterId);

/// <summary>
/// Base class of integration tests. Resets the database before each test and offers an HTTP client, DI scopes
/// (<see cref="WithScopeAsync"/>), direct SQL helpers and JWT-authenticated clients.
/// </summary>
[Collection(ApiCollection.Name)]
public abstract class ApiTestBase(OpenPosFixture fixture) : IAsyncLifetime
{
    protected OpenPosFixture Fixture { get; } = fixture;

    protected HttpClient Client { get; private set; } = null!;

    protected IServiceProvider Services => Fixture.Factory.Services;

    protected CommandCounter Counter => Services.GetRequiredService<CommandCounter>();

    protected EventCollector Events => Services.GetRequiredService<EventCollector>();

    protected TestClock Clock => Services.GetRequiredService<TestClock>();

    /// <summary>JSON options of the API (snake_case, UPPER_SNAKE enums) for building and reading bodies in tests.</summary>
    public static JsonSerializerOptions Json { get; } = CreateJsonOptions();

    private readonly List<HttpClient> _clients = [];
    private SetupInfo? _setup;
    private HttpClient? _admin;
    private int _pinCounter;

    public async ValueTask InitializeAsync()
    {
        await Fixture.ResetAsync();
        Counter.Reset();
        Services.GetRequiredService<SalesStubs>().Reset();
        Services.GetRequiredService<FaultInjector>().FailNextPaymentRecording = false;
        Events.Reset();
        Clock.Reset();
        Client = Fixture.Factory.CreateClient();
    }

    public ValueTask DisposeAsync()
    {
        Client.Dispose();
        foreach (var client in _clients)
        {
            client.Dispose();
        }

        return ValueTask.CompletedTask;
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions();
        OpenPos.Web.Json.JsonSetup.Configure(options);
        return options;
    }

    // ----- accessing the API as someone ---------------------------------------------------------------------------------

    /// <summary>The password of every user created by the helpers (long, not compromised, free of the usernames used by the helpers).</summary>
    public const string TestPassword = "Quartz-Lantern-Harvest-2049";

    /// <summary>
    /// Runs the first-run wizard through the API (business, administrator, main branch, "Caja 1" and a default terminal) and opens the
    /// SetupGate. Idempotent within a test. The business uses COP, the NIT <c>800197268-4</c> and the time zone America/Bogota.
    /// </summary>
    protected async Task<SetupInfo> CompleteSetupAsync()
    {
        if (_setup is not null)
        {
            return _setup;
        }

        const string username = "admin";
        var response = await Client.PostAsJsonAsync("/api/v1/setup", new
        {
            business = new
            {
                legal_name = "Tienda de Prueba SAS",
                trade_name = "La Tienda",
                tax_id = "800197268-4",
                address = "Calle 1 # 2-3",
                city = "Bogota",
                country_code = "CO",
                base_currency = "COP",
                timezone = "America/Bogota",
            },
            admin = new { username, full_name = "Administrador", password = TestPassword, pin = NextPin() },
        }, Json);
        Assert.True(System.Net.HttpStatusCode.OK == response.StatusCode, await response.Content.ReadAsStringAsync());

        var body = JsonNode.Parse(await response.Content.ReadAsStringAsync())!;
        _setup = new SetupInfo(
            username,
            TestPassword,
            body["admin_user_id"]!.GetValue<Guid>(),
            body["branch_id"]!.GetValue<Guid>(),
            body["register_id"]!.GetValue<Guid>(),
            body["terminal"]!["terminal_id"]!.GetValue<Guid>(),
            body["terminal"]!["device_token"]!.GetValue<string>());
        return _setup;
    }

    /// <summary>A client signed in as the administrator created by <see cref="CompleteSetupAsync"/> (runs the setup when needed).</summary>
    protected async Task<HttpClient> CreateAdminClientAsync()
    {
        if (_admin is not null)
        {
            return _admin;
        }

        var setup = await CompleteSetupAsync();
        _admin = await LoginAsync(setup.AdminUsername, setup.AdminPassword);
        return _admin;
    }

    /// <summary>Signs in with username and password (optionally from a terminal) and returns a client carrying the access token.</summary>
    protected async Task<HttpClient> LoginAsync(string username, string password, string? deviceToken = null)
    {
        var client = NewClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login") { Content = JsonContent.Create(new { username, password }, options: Json) };
        if (deviceToken is not null)
        {
            request.Headers.Add("X-Device-Token", deviceToken);
            client.DefaultRequestHeaders.Add("X-Device-Token", deviceToken);
        }

        var response = await client.SendAsync(request);
        Assert.True(System.Net.HttpStatusCode.OK == response.StatusCode, await response.Content.ReadAsStringAsync());
        var token = JsonNode.Parse(await response.Content.ReadAsStringAsync())!["access_token"]!.GetValue<string>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    /// <summary>Creates a user with a system or custom role (assigned to all branches) through the administrator's API.</summary>
    protected async Task<TestUser> CreateUserAsync(string roleCode, string? username = null, bool withPin = true, string? password = null)
    {
        var admin = await CreateAdminClientAsync();
        username ??= $"{roleCode}-{Guid.NewGuid().ToString("N")[..8]}";
        password ??= TestPassword;
        var pin = withPin ? NextPin() : null;
        var response = await admin.PostAsJsonAsync("/api/v1/users", new
        {
            username,
            full_name = $"Test {roleCode} {username}",
            password,
            pin,
            must_change_password = false,
            roles = new[] { new { role_code = roleCode } },
        }, Json);
        Assert.True(System.Net.HttpStatusCode.Created == response.StatusCode, await response.Content.ReadAsStringAsync());
        var id = JsonNode.Parse(await response.Content.ReadAsStringAsync())!["id"]!.GetValue<Guid>();
        return new TestUser(id, username, password, pin, roleCode);
    }

    /// <summary>A client signed in as a new user with the <c>supervisor</c> role (the PIN is in <see cref="TestUser.Pin"/> of the returned user).</summary>
    protected async Task<(HttpClient Client, TestUser User)> CreateSupervisorClientAsync()
    {
        var user = await CreateUserAsync("supervisor");
        return (await LoginAsync(user.Username, user.Password), user);
    }

    /// <summary>
    /// A cashier on a paired terminal: pairs a new terminal with the default register (pairing code issued by the administrator),
    /// creates a <c>cajero</c> user with a PIN and signs in with the PIN. The client sends <c>X-Device-Token</c> on every request.
    /// </summary>
    protected async Task<CashierSession> CreateCashierClientAsync()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var (terminalId, deviceToken) = await PairTerminalAsync(admin, setup.RegisterId);
        var user = await CreateUserAsync("cajero");

        var client = NewClient();
        client.DefaultRequestHeaders.Add("X-Device-Token", deviceToken);
        var response = await client.PostAsJsonAsync("/api/v1/auth/pin-login", new { username = user.Username, pin = user.Pin }, Json);
        Assert.True(System.Net.HttpStatusCode.OK == response.StatusCode, await response.Content.ReadAsStringAsync());
        var token = JsonNode.Parse(await response.Content.ReadAsStringAsync())!["access_token"]!.GetValue<string>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return new CashierSession(client, user, terminalId, deviceToken, setup.BranchId, setup.RegisterId);
    }

    /// <summary>Issues a pairing code for the register (as <paramref name="admin"/>) and exchanges it for a terminal identity.</summary>
    protected async Task<(Guid TerminalId, string DeviceToken)> PairTerminalAsync(HttpClient admin, Guid registerId, string name = "Terminal de prueba")
    {
        var codeResponse = await admin.PostAsync($"/api/v1/registers/{registerId}/pairing-codes", null);
        Assert.True(System.Net.HttpStatusCode.OK == codeResponse.StatusCode, await codeResponse.Content.ReadAsStringAsync());
        var code = JsonNode.Parse(await codeResponse.Content.ReadAsStringAsync())!["code"]!.GetValue<string>();

        var pair = await Client.PostAsJsonAsync("/api/v1/terminals/pair", new { code, name, platform = "tests" }, Json);
        Assert.True(System.Net.HttpStatusCode.OK == pair.StatusCode, await pair.Content.ReadAsStringAsync());
        var body = JsonNode.Parse(await pair.Content.ReadAsStringAsync())!;
        return (body["terminal_id"]!.GetValue<Guid>(), body["device_token"]!.GetValue<string>());
    }

    /// <summary>A new HTTP client of the test host that is disposed with the test.</summary>
    protected HttpClient NewClient()
    {
        var client = Fixture.Factory.CreateClient();
        _clients.Add(client);
        return client;
    }

    /// <summary>A PIN that passes the PIN policy and is different every call within a test.</summary>
    protected string NextPin()
    {
        string[] pins = ["4827", "7391", "2864", "9153", "6428", "3719", "5086", "8274", "1963", "7240"];
        return pins[Interlocked.Increment(ref _pinCounter) % pins.Length];
    }

    /// <summary>Runs <paramref name="action"/> in a fresh DI scope, like a request or a job would.</summary>
    protected async Task WithScopeAsync(Func<IServiceProvider, Task> action)
    {
        await using var scope = Services.CreateAsyncScope();
        await action(scope.ServiceProvider);
    }

    protected async Task<T> WithScopeAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = Services.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    /// <summary>Marks the first-run setup as completed so the SetupGate lets requests through.</summary>
    protected Task SetSetupCompletedAsync() =>
        WithScopeAsync(async sp =>
        {
            await using var tx = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            await sp.GetRequiredService<ISystemStateStore>().SetAsync(SystemStateKeys.SetupCompleted, "true");
            await tx.CommitAsync();
        });

    /// <summary>
    /// A client carrying a valid access token for a user that holds exactly <paramref name="permissions"/> (through a throw-away role
    /// assigned to all branches). The user and role are inserted straight into the database; the permissions are then resolved from
    /// the database like for any real user.
    /// </summary>
    protected HttpClient CreateAuthenticatedClient(params string[] permissions) => CreateAuthenticatedClient(Guid.CreateVersion7(), permissions);

    protected HttpClient CreateAuthenticatedClient(Guid userId, params string[] permissions)
    {
        CreateUserWithPermissionsAsync(userId, permissions).GetAwaiter().GetResult();

        var jwt = Services.GetRequiredService<JwtTokenService>();
        var token = jwt.Issue(new AccessTokenSubject(
            userId,
            BranchId: Guid.CreateVersion7(),
            TerminalId: null,
            RegisterId: null,
            SessionId: Guid.CreateVersion7(),
            PermVersion: 1));

        var client = NewClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
        return client;
    }

    private async Task CreateUserWithPermissionsAsync(Guid userId, string[] permissions)
    {
        var roleId = Guid.CreateVersion7();
        await ExecuteSqlAsync(
            """
            INSERT INTO identity.roles (id, code, name, is_system, limits, version, created_at, updated_at)
            VALUES (@role, @code, @code, false, '{}'::jsonb, 1, now(), now())
            """,
            ("role", roleId),
            ("code", "t-" + roleId.ToString("N")));
        foreach (var permission in permissions)
        {
            await ExecuteSqlAsync("INSERT INTO identity.role_permissions (role_id, permission_code) VALUES (@role, @code)", ("role", roleId), ("code", permission));
        }

        await ExecuteSqlAsync(
            """
            INSERT INTO identity.users (id, username, full_name, password_hash, status, failed_attempts, lockout_count, must_change_password, perm_version, is_service_account, version, created_at, updated_at)
            VALUES (@user, @username, 'Test user', 'not-a-real-hash', 'ACTIVE', 0, 0, false, 1, false, 1, now(), now())
            """,
            ("user", userId),
            ("username", "t" + userId.ToString("N")));
        await ExecuteSqlAsync(
            "INSERT INTO identity.user_roles (id, user_id, role_id, branch_id) VALUES (@id, @user, @role, NULL)",
            ("id", Guid.CreateVersion7()),
            ("user", userId),
            ("role", roleId));
    }

    /// <summary>
    /// PUTs <paramref name="body"/> to <paramref name="url"/> with the current version as <c>If-Match</c>, read with a GET of
    /// <paramref name="readUrl"/> (default: the same URL). Without a readable ETag the request goes out without the header.
    /// </summary>
    protected async Task<HttpResponseMessage> PutLatestAsync(HttpClient client, string url, object body, string? readUrl = null)
    {
        var read = await client.GetAsync(readUrl ?? url);
        using var request = new HttpRequestMessage(HttpMethod.Put, url) { Content = JsonContent.Create(body, options: Json) };
        if (read.Headers.ETag is { } tag)
        {
            request.Headers.TryAddWithoutValidation("If-Match", tag.Tag);
        }

        return await client.SendAsync(request);
    }

    /// <summary>The <c>after</c> payload of the single <c>security.permission_denied</c> audit entry with the code, or null when there is none.</summary>
    protected async Task<JsonNode?> DeniedAuditAsync(string code)
    {
        var rows = await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'security.permission_denied' AND after->>'code' = @code", ("code", code));
        Assert.True(rows <= 1, $"{rows} denial entries for {code}");
        var json = await ScalarAsync<string>("SELECT after::text FROM platform.audit_log WHERE action = 'security.permission_denied' AND after->>'code' = @code", ("code", code));
        return json is null ? null : JsonNode.Parse(json);
    }

    protected async Task<T?> ScalarAsync<T>(string sql, params (string Name, object? Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(Fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        var result = await command.ExecuteScalarAsync();
        return result is null or DBNull ? default : (T)result;
    }

    /// <summary>Polls <c>pg_locks</c> until at least <paramref name="count"/> sessions are blocked waiting for an advisory lock, so a test knows a request is really parked on it.</summary>
    /// <param name="count">The number of waiting sessions to wait for.</param>
    /// <param name="timeout">How long to wait before failing.</param>
    protected async Task WaitForAdvisoryLockWaitersAsync(int count, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(30));
        long waiting;
        while ((waiting = await ScalarAsync<long>("SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND NOT granted")) < count)
        {
            Assert.True(DateTime.UtcNow < deadline, $"Expected {count} sessions waiting for an advisory lock, found {waiting}");
            await Task.Delay(TimeSpan.FromMilliseconds(25));
        }
    }

    protected async Task<int> ExecuteSqlAsync(string sql, params (string Name, object? Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(Fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        }

        return await command.ExecuteNonQueryAsync();
    }
}
