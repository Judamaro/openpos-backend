// SPDX-License-Identifier: AGPL-3.0-or-later
using Npgsql;
using Respawn;
using Testcontainers.PostgreSql;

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

    public string ConnectionString => _container?.GetConnectionString() ?? throw new InvalidOperationException("Container not started.");

    public async ValueTask InitializeAsync()
    {
        ConfigurePodmanIfPresent();

        _container = new PostgreSqlBuilder(PostgresImage).Build();
        await _container.StartAsync();

        Factory = new OpenPosApiFactory(ConnectionString);
        using (Factory.CreateClient())
        {
            // Creating the first client boots the host, which runs the migrations.
        }

        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        _respawner = await Respawner.CreateAsync(connection, new RespawnerOptions
        {
            DbAdapter = DbAdapter.Postgres,
            SchemasToInclude = ["platform"],
            TablesToIgnore = [new Respawn.Graph.Table("platform", "__ef_migrations_history")],
        });
    }

    public async Task ResetAsync()
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await _respawner!.ResetAsync(connection);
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
