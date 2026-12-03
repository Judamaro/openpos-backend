// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Benchmarks;

/// <summary>
/// One PostgreSQL container and one in-process API host, with a business set up through the wizard, 50,000 catalog variants, a terminal
/// paired to the default register and a cashier with a PIN. Mirrors the integration test fixture (same image, same least-privilege role).
/// </summary>
internal sealed class BenchmarkEnvironment : IAsyncDisposable
{
    public const string PostgresImage = "docker.io/library/postgres:17-alpine";

    public const int VariantCount = 50_000;

    public const string AdminUsername = "admin";

    public const string AdminPassword = "Quartz-Lantern-Harvest-2049";

    public const string CashierUsername = "cajero1";

    public const string CashierPassword = "Quartz-Lantern-Harvest-2050";

    public const string CashierPin = "4827";

    private const string AppRolePassword = "openpos-app-benchmark-password";

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private PostgreSqlContainer? _container;
    private WebApplicationFactory<Program>? _factory;

    /// <summary>Gets the device token of the paired terminal.</summary>
    public string DeviceToken { get; private set; } = string.Empty;

    /// <summary>Starts the container and the host, runs the wizard, seeds the catalog and creates the cashier.</summary>
    /// <returns>A task that completes when the environment is ready.</returns>
    public async Task StartAsync()
    {
        ConfigurePodmanIfPresent();
        _container = new PostgreSqlBuilder(PostgresImage).Build();
        await _container.StartAsync();

        var owner = _container.GetConnectionString();
        var app = new NpgsqlConnectionStringBuilder(owner) { Username = "openpos_app", Password = AppRolePassword }.ConnectionString;
        var scratch = Path.Combine(Path.GetTempPath(), "openpos-benchmarks-" + Guid.NewGuid().ToString("N"));
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseContentRoot(ApiContentRoot());
            builder.UseSetting("ConnectionStrings:Default", app);
            builder.UseSetting("ConnectionStrings:Migrations", owner);
            builder.UseSetting("Database:AppRolePassword", AppRolePassword);
            builder.UseSetting("Database:MigrateOnStartup", "true");
            builder.UseSetting("Jwt:SigningKey", "benchmarks-signing-key-0123456789abcdef-0123456789");
            builder.UseSetting("Jwt:AccessTokenMinutes", "1440");
            builder.UseSetting("Assets:Path", Path.Combine(scratch, "assets"));
            builder.UseSetting("Backups:Path", Path.Combine(scratch, "backups"));
            builder.UseSetting("Backups:EncryptionKey", Convert.ToBase64String(new byte[32]));
            builder.UseSetting("Audit:ArchiveSigningKey", "benchmarks-audit-archive-signing-key");
            builder.UseSetting("RateLimiting:PublicPerMinute", "1000000");
            builder.UseSetting("RateLimiting:ApiKeyPerMinute", "1000000");
            builder.UseSetting("Serilog:MinimumLevel:Default", "Warning");
            builder.UseSetting("Serilog:MinimumLevel:Override:OpenPos", "Warning");
        });

        using var admin = CreateClient();
        var registerId = await RunSetupAsync(admin);
        await SeedCatalogAsync(owner);
        await CreateCashierAsync(admin, registerId);
    }

    /// <summary>Creates a client of the in-process host.</summary>
    /// <returns>A new HTTP client.</returns>
    public HttpClient CreateClient() => _factory!.CreateClient();

    /// <summary>Signs in with a password and returns the access token.</summary>
    /// <param name="client">The client to use.</param>
    /// <param name="username">The user name.</param>
    /// <param name="password">The password.</param>
    /// <returns>The access token.</returns>
    public static async Task<string> LoginAsync(HttpClient client, string username, string password) =>
        await TokenAsync(await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password }, Json));

    /// <summary>Signs in with a PIN from the paired terminal and returns the access token.</summary>
    /// <param name="client">A client that carries <c>X-Device-Token</c>.</param>
    /// <returns>The access token.</returns>
    public static async Task<string> PinLoginAsync(HttpClient client) =>
        await TokenAsync(await client.PostAsJsonAsync("/api/v1/auth/pin-login", new { username = CashierUsername, pin = CashierPin }, Json));

    /// <summary>A client of the paired terminal that is not signed in yet.</summary>
    /// <returns>A client that sends <c>X-Device-Token</c>.</returns>
    public HttpClient CreateTerminalClient()
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-Device-Token", DeviceToken);
        return client;
    }

    /// <summary>A client of the paired terminal signed in as the cashier.</summary>
    /// <returns>A client that sends <c>X-Device-Token</c> and the bearer token.</returns>
    public async Task<HttpClient> CreateCashierClientAsync()
    {
        var client = CreateTerminalClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await PinLoginAsync(client));
        return client;
    }

    public async ValueTask DisposeAsync()
    {
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }

        if (_container is not null)
        {
            try
            {
                await _container.DisposeAsync();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[benchmarks] container cleanup failed (ignored): {ex.Message}");
            }
        }
    }

    private static async Task<string> TokenAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        response.EnsureSuccessStatusCode();
        return JsonNode.Parse(body)!["access_token"]!.GetValue<string>();
    }

    private async Task<Guid> RunSetupAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/v1/setup", new
        {
            business = new
            {
                legal_name = "Tienda de Benchmarks SAS",
                trade_name = "La Tienda",
                tax_id = "800197268-4",
                address = "Calle 1 # 2-3",
                city = "Bogota",
                country_code = "CO",
                base_currency = "COP",
                timezone = "America/Bogota",
            },
            admin = new { username = AdminUsername, full_name = "Administrador", password = AdminPassword, pin = "7391" },
        }, Json);
        var body = await response.Content.ReadAsStringAsync();
        response.EnsureSuccessStatusCode();
        return JsonNode.Parse(body)!["register_id"]!.GetValue<Guid>();
    }

    private async Task CreateCashierAsync(HttpClient anonymous, Guid registerId)
    {
        using var admin = CreateClient();
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await LoginAsync(anonymous, AdminUsername, AdminPassword));

        var codeResponse = await admin.PostAsync($"/api/v1/registers/{registerId}/pairing-codes", null);
        var code = JsonNode.Parse(await codeResponse.Content.ReadAsStringAsync())!["code"]!.GetValue<string>();
        var pair = await anonymous.PostAsJsonAsync("/api/v1/terminals/pair", new { code, name = "Terminal de benchmarks", platform = "benchmarks" }, Json);
        var pairBody = await pair.Content.ReadAsStringAsync();
        pair.EnsureSuccessStatusCode();
        DeviceToken = JsonNode.Parse(pairBody)!["device_token"]!.GetValue<string>();

        var user = await admin.PostAsJsonAsync("/api/v1/users", new
        {
            username = CashierUsername,
            full_name = "Cajero de benchmarks",
            password = CashierPassword,
            pin = CashierPin,
            must_change_password = false,
            roles = new[] { new { role_code = "cajero" } },
        }, Json);
        var userBody = await user.Content.ReadAsStringAsync();
        user.EnsureSuccessStatusCode();
        _ = userBody;

        // The seeded data must be reachable through the API before anything is measured.
        using var cashier = await CreateCashierClientAsync();
        Require(await cashier.GetStringAsync("/api/v1/pos/search?q=" + Uri.EscapeDataString("café")), "search for 'café'");
        Require(await cashier.GetStringAsync("/api/v1/pos/lookup?code=" + CodeSamples.Barcode(1234)), "barcode lookup");
        Require(await cashier.GetStringAsync("/api/v1/pos/lookup?code=" + CodeSamples.Sku(1234)), "SKU lookup");
    }

    private static void Require(string body, string what)
    {
        if (body.Length < 20)
        {
            throw new InvalidOperationException($"The seeded catalog returned nothing for {what}: {body}");
        }
    }

    /// <summary>
    /// Inserts one product with one default variant and one barcode per row of <c>generate_series</c> straight into the catalog tables (a
    /// single round trip per table, the same rows the API would write), so every search index is populated, then refreshes the statistics.
    /// </summary>
    private static async Task SeedCatalogAsync(string ownerConnectionString)
    {
        await using var connection = new NpgsqlConnection(ownerConnectionString);
        await connection.OpenAsync();
        var sql = string.Create(CultureInfo.InvariantCulture,
            $"""
            INSERT INTO catalog.products (id, name, brand, track_stock, sell_by, uom, allow_zero_price, allow_negative_stock, no_discount, status, created_at, updated_at, created_by, version)
            SELECT md5('p' || g)::uuid,
                   (ARRAY['Café','Azúcar','Jabón','Limón','Pañal','Galletas','Leche','Arroz','Aceite','Mantequilla','Chocolate','Té','Jamón','Atún','Frijol','Maní','Crema dental','Detergente','Gaseosa','Cerveza'])[g % 20 + 1]
                     || ' ' || (ARRAY['clásico','premium','light','orgánico','familiar','tradicional','intenso','suave'])[g % 8 + 1]
                     || ' ' || (g % 997)::text || ' ' || (ARRAY['250 g','500 g','1 kg','400 ml','1 L','2 L','pack x6','unidad'])[g % 8 + 1],
                   (ARRAY['Alpina','Colanta','Nestlé','Postobón','Bavaria','Familia','Colgate','Alquería','Zenú','Ramo'])[g % 10 + 1],
                   true, 'UNIT', 'unit', false, false, false, 'ACTIVE', now(), now(), NULL, 1
              FROM generate_series(1, {VariantCount}) g;

            INSERT INTO catalog.product_variants (id, product_id, sku, price, cost, is_default, status, created_at, updated_at, created_by, version)
            SELECT md5('v' || g)::uuid, md5('p' || g)::uuid, 'SKU-' || lpad(g::text, 6, '0'),
                   (1000 + (g % 500) * 100)::numeric(19,4), (600 + (g % 500) * 60)::numeric(19,4), true, 'ACTIVE', now(), now(), NULL, 1
              FROM generate_series(1, {VariantCount}) g;

            INSERT INTO catalog.variant_barcodes (id, variant_id, code, symbology, created_at, updated_at, created_by)
            SELECT md5('b' || g)::uuid, md5('v' || g)::uuid, '7702' || lpad(g::text, 9, '0'), 'EAN13', now(), now(), NULL
              FROM generate_series(1, {VariantCount}) g;

            ANALYZE catalog.products;
            ANALYZE catalog.product_variants;
            ANALYZE catalog.variant_barcodes;
            """);
        await using var command = new NpgsqlCommand(sql, connection) { CommandTimeout = 600 };
        await command.ExecuteNonQueryAsync();
    }

    // Not a test project, so Mvc.Testing does not generate the content root attribute: point the host at the API project folder.
    private static string ApiContentRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "OpenPos.slnx")))
        {
            directory = directory.Parent;
        }

        return Path.Combine(directory?.FullName ?? throw new InvalidOperationException("OpenPos.slnx not found above " + AppContext.BaseDirectory), "src", "Hosts", "OpenPos.Api");
    }

    private static void ConfigurePodmanIfPresent()
    {
        if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DOCKER_HOST")))
        {
            return;
        }

        var uid = Environment.GetEnvironmentVariable("UID") ?? "1000";
        var socket = $"/run/user/{uid}/podman/podman.sock";
        if (File.Exists(socket))
        {
            Environment.SetEnvironmentVariable("DOCKER_HOST", "unix://" + socket);
            Environment.SetEnvironmentVariable("TESTCONTAINERS_RYUK_DISABLED", "true");
        }
    }
}
