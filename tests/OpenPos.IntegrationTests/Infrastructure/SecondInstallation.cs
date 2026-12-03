// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Infrastructure;

/// <summary>A second, empty OpenPOS installation (its own database in the fixture's PostgreSQL container, its own API host and asset folder): the target of <c>pos import-full</c>.</summary>
public sealed class SecondInstallation : IAsyncDisposable
{
    private readonly string _administrationConnectionString;
    private readonly List<HttpClient> _clients = [];

    private SecondInstallation(string administrationConnectionString, string databaseName, string ownerConnectionString, OpenPosApiFactory factory)
    {
        _administrationConnectionString = administrationConnectionString;
        DatabaseName = databaseName;
        OwnerConnectionString = ownerConnectionString;
        Factory = factory;
    }

    public string DatabaseName { get; }

    public string OwnerConnectionString { get; }

    public OpenPosApiFactory Factory { get; }

    /// <summary>Creates the database, boots the host (which migrates it) and returns the installation.</summary>
    public static async Task<SecondInstallation> CreateAsync(OpenPosFixture fixture)
    {
        var name = "import_" + Guid.NewGuid().ToString("N")[..12];
        await using (var admin = new NpgsqlConnection(fixture.ConnectionString))
        {
            await admin.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", admin);
            await create.ExecuteNonQueryAsync();
        }

        var owner = new NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Database = name }.ConnectionString;
        var app = new NpgsqlConnectionStringBuilder(fixture.AppConnectionString) { Database = name }.ConnectionString;
        var factory = new OpenPosApiFactory(owner, app, OpenPosFixture.AppRolePassword);
        using (factory.CreateClient())
        {
            // Creating the first client boots the host, which migrates the new database.
        }

        return new SecondInstallation(fixture.ConnectionString, name, owner, factory);
    }

    public HttpClient NewClient()
    {
        var client = Factory.CreateClient();
        _clients.Add(client);
        return client;
    }

    public async Task<T> WithScopeAsync<T>(Func<IServiceProvider, Task<T>> action)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider);
    }

    public async Task<T?> ScalarAsync<T>(string sql)
    {
        await using var connection = new NpgsqlConnection(OwnerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        var value = await command.ExecuteScalarAsync();
        return value is null or DBNull ? default : (T)value;
    }

    /// <summary>Rows per table of every OpenPOS schema of this installation.</summary>
    public async Task<SortedDictionary<string, long>> RowCountsAsync()
    {
        await using var connection = new NpgsqlConnection(OwnerConnectionString);
        await connection.OpenAsync();
        var catalog = await DatabaseCatalog.LoadAsync(connection, CancellationToken.None);
        var counts = new SortedDictionary<string, long>(StringComparer.Ordinal);
        foreach (var table in catalog.Tables)
        {
            await using var command = new NpgsqlCommand($"SELECT count(*) FROM {table.Qualified}", connection);
            counts[table.Key] = (long)(await command.ExecuteScalarAsync())!;
        }

        return counts;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var client in _clients)
        {
            client.Dispose();
        }

        await Factory.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await using var admin = new NpgsqlConnection(_administrationConnectionString);
        await admin.OpenAsync();
        await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{DatabaseName}\" WITH (FORCE)", admin);
        await drop.ExecuteNonQueryAsync();
    }
}
