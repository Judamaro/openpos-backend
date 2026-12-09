// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Infrastructure;

/// <summary>
/// One PostgreSQL container and one API host shared by the whole <c>"api"</c> collection. The schema is migrated once
/// (the API migrates at startup) and Respawn wipes the data between tests.
/// </summary>
/// <remarks>
/// Under podman set <c>DOCKER_HOST=unix:///run/user/1000/podman/podman.sock</c> and <c>TESTCONTAINERS_RYUK_DISABLED=true</c>
/// (see tests/README.md). If neither is defined and a rootless podman socket exists, the fixture configures them itself.
/// </remarks>
public sealed class OpenPosFixture : IAsyncLifetime
{
    public const string PostgresImage = "docker.io/library/postgres:17-alpine";

    private PostgreSqlContainer? _container;
    private Respawner? _respawner;

    public OpenPosApiFactory Factory { get; private set; } = null!;

    /// <summary>The password of the <c>openpos_app</c> login role the API host runs with.</summary>
    public const string AppRolePassword = "openpos-app-test-password";

    /// <summary>Gets the connection string of the restricted <c>openpos_app</c> role (the one the API host uses).</summary>
    public string AppConnectionString => new NpgsqlConnectionStringBuilder(ConnectionString)
    {
        Username = "openpos_app",
        Password = AppRolePassword,
    }.ConnectionString;

    public string ConnectionString => _container?.GetConnectionString() ?? throw new InvalidOperationException("Container not started.");

    public async ValueTask InitializeAsync()
    {
        ConfigurePodmanIfPresent();

        _container = new PostgreSqlBuilder(PostgresImage).Build();
        await _container.StartAsync();

        Factory = new OpenPosApiFactory(ConnectionString, AppConnectionString, AppRolePassword);
        using (Factory.CreateClient())
        {
            // Creating the first client boots the host, which runs the migrations.
        }

        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        _respawner = await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.Postgres,
            SchemasToInclude = ["platform", "organization", "identity", "catalog", "inventory", "cash", "customers", "sales", "reporting", "purchasing", "integrations", "sync"],
            TablesToIgnore =
            [
                new Respawn.Graph.Table("platform", "__ef_migrations_history"),
                new Respawn.Graph.Table("organization", "__ef_migrations_history"),
                new Respawn.Graph.Table("identity", "__ef_migrations_history"),
                new Respawn.Graph.Table("catalog", "__ef_migrations_history"),
                new Respawn.Graph.Table("inventory", "__ef_migrations_history"),
                new Respawn.Graph.Table("cash", "__ef_migrations_history"),
                new Respawn.Graph.Table("customers", "__ef_migrations_history"),
                new Respawn.Graph.Table("sales", "__ef_migrations_history"),
                new Respawn.Graph.Table("reporting", "__ef_migrations_history"),
                new Respawn.Graph.Table("purchasing", "__ef_migrations_history"),
                new Respawn.Graph.Table("integrations", "__ef_migrations_history"),
                new Respawn.Graph.Table("sync", "__ef_migrations_history"),

                // Reference data seeded by the migrators: kept between tests.
                new Respawn.Graph.Table("organization", "currencies"),
                new Respawn.Graph.Table("organization", "currency_denominations"),
                new Respawn.Graph.Table("identity", "permissions"),
                new Respawn.Graph.Table("inventory", "adjustment_reasons"),
                new Respawn.Graph.Table("cash", "cash_movement_reasons"),
                new Respawn.Graph.Table("sales", "discount_reasons"),
                new Respawn.Graph.Table("sales", "void_reasons"),
            ],
        });
    }

    public async Task ResetAsync()
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await _respawner!.ResetAsync(connection);

        // Roles, role permissions and the security settings are wiped with the rest: seed them again.
        await IdentitySeeder.SeedAsync(ConnectionString, CancellationToken.None);

        // The default payment methods and the system customer "Consumidor final" are rows that tests may edit: restore them too.
        await CashSeed.SeedPaymentMethodsAsync(ConnectionString);
        await CustomersSeed.SeedAsync(ConnectionString);

        // The default print templates are editable rows too.
        await using var templates = new NpgsqlCommand(OpenPos.Modules.Sales.Infrastructure.Persistence.SalesSeed.PrintTemplatesSql, connection);
        await templates.ExecuteNonQueryAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (Factory is not null)
        {
            await Factory.DisposeAsync();
        }

        if (_container is not null)
        {
            try
            {
                await _container.DisposeAsync();
            }
            catch (Exception ex)
            {
                // Rootless podman sometimes fails to tear down the container network ("kill network process: permission
                // denied") although the container is already stopped. Cleanup problems must not fail the tests.
                Console.Error.WriteLine($"[OpenPosFixture] container cleanup failed (ignored): {ex.Message}");
            }
        }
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

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<OpenPosFixture>
{
    public const string Name = "api";
}
