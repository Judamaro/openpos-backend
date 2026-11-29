// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>Helpers of the F7 tests: a database with real sales, the backup folder, per-table row counts and the wipe that simulates a lost database.</summary>
public abstract class PlatformTestBase(OpenPosFixture fixture) : ReportingTestBase(fixture)
{
    protected string BackupsPath => Fixture.Factory.BackupsPath;

    protected async Task<HttpResponseMessage> PostBackupAsync(HttpClient client) => await client.PostAsync("/api/v1/backups", null);

    protected async Task<JsonNode> TakeBackupAsync(HttpClient client) => await OkAsync(await PostBackupAsync(client), HttpStatusCode.Created);

    protected string FileOf(JsonNode backup) => Path.Combine(BackupsPath, backup["file_name"]!.GetValue<string>());

    /// <summary>A shop with history: products, two cashiers' worth of sales through the till, a customer, an API key and an asset.</summary>
    protected async Task<(SetupInfo Setup, HttpClient Admin, StoredAsset Asset)> SeedBusinessAsync()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var till = await OpenTillAsync();
        var coffee = await PlainProductAsync("Café molido 500g", "18500.0000");
        var sugar = await PlainProductAsync("Azúcar 1kg", "4200.0000");
        await CashSaleAsync(till, coffee, 18500m, 2m);
        await CashSaleAsync(till, sugar, 4200m, 3m);
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/v1/customers", new { full_name = "Ana Pérez" }, Json)).StatusCode);
        var asset = await WithScopeAsync(async sp =>
        {
            await using var transaction = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            var stored = await sp.GetRequiredService<IAssetStore>().SaveAsync(Encoding.UTF8.GetBytes("logo bytes of the shop " + Guid.NewGuid()), "image/png");
            await transaction.CommitAsync();
            return stored;
        });
        await ProcessOutboxAsync();

        // The settings row is created on first read: make it exist before anything is counted.
        await GetAsync(admin, "/api/v1/settings/backups");
        return (setup, admin, asset);
    }

    /// <summary>Rows per table of every OpenPOS schema, counted like a backup counts them.</summary>
    protected async Task<SortedDictionary<string, long>> RowCountsAsync()
    {
        await using var connection = new NpgsqlConnection(Fixture.ConnectionString);
        await connection.OpenAsync();
        var catalog = await DatabaseCatalog.LoadAsync(connection, CancellationToken.None);
        var counts = new SortedDictionary<string, long>(StringComparer.Ordinal);
        foreach (var table in catalog.Tables)
        {
            await using var command = new NpgsqlCommand($"SELECT count(*) FROM {table.Qualified}{table.DumpFilter}", connection);
            counts[table.Key] = (long)(await command.ExecuteScalarAsync())!;
        }

        return counts;
    }

    /// <summary>Empties every table of every OpenPOS schema (a lost database) and the asset store.</summary>
    protected async Task WipeEverythingAsync()
    {
        await using var connection = new NpgsqlConnection(Fixture.ConnectionString);
        await connection.OpenAsync();
        var catalog = await DatabaseCatalog.LoadAsync(connection, CancellationToken.None);
        await using (var truncate = new NpgsqlCommand($"TRUNCATE TABLE {string.Join(", ", catalog.Tables.Select(table => table.Qualified))} RESTART IDENTITY CASCADE", connection))
        {
            await truncate.ExecuteNonQueryAsync();
        }

        if (Directory.Exists(Fixture.Factory.AssetsPath))
        {
            Directory.Delete(Fixture.Factory.AssetsPath, recursive: true);
        }
    }

    /// <summary>A scheduled backup, taken by the service like the daily job does.</summary>
    protected Task<Result<Backup>> TakeScheduledBackupAsync() =>
        WithScopeAsync(sp => sp.GetRequiredService<IBackupService>().CreateAsync(BackupKind.Scheduled, null, CancellationToken.None));

    protected Task<Result<RestoreResultDto>> RestoreFileAsync(string path, string? key = null) =>
        WithScopeAsync(sp => sp.GetRequiredService<IBackupService>().RestoreFileAsync(path, key, null, CancellationToken.None));

    protected static string Sha256Hex(byte[] bytes) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
}
