// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Net.Http.Headers;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Application.Abstractions.Security;
using OpenPos.Infrastructure.Security;
using OpenPos.IntegrationTests.Probe;
using OpenPos.Modules.Platform.Contracts;

namespace OpenPos.IntegrationTests.Infrastructure;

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

    public async ValueTask InitializeAsync()
    {
        await Fixture.ResetAsync();
        Counter.Reset();
        Events.Reset();
        Client = Fixture.Factory.CreateClient();
    }

    public ValueTask DisposeAsync()
    {
        Client.Dispose();
        return ValueTask.CompletedTask;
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

    /// <summary>A client carrying a valid access token whose <c>perm</c> claims are <paramref name="permissions"/>.</summary>
    protected HttpClient CreateAuthenticatedClient(params string[] permissions) => CreateAuthenticatedClient(Guid.CreateVersion7(), permissions);

    protected HttpClient CreateAuthenticatedClient(Guid userId, params string[] permissions)
    {
        var jwt = Services.GetRequiredService<JwtTokenService>();
        var token = jwt.Issue(new AccessTokenSubject(
            userId,
            BranchId: Guid.CreateVersion7(),
            TerminalId: null,
            RegisterId: null,
            SessionId: Guid.CreateVersion7(),
            PermVersion: 1,
            AdditionalClaims: new Dictionary<string, string> { [OpenPosClaims.Permission] = string.Join(' ', permissions) }));

        var client = Fixture.Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
        return client;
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
