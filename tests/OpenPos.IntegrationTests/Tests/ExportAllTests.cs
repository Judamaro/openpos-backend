// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>OSS-05: the full data export as an export job, its content, the absence of secrets and the optional password.</summary>
[Collection(ApiCollection.Name)]
public sealed class ExportAllTests(OpenPosFixture fixture) : PlatformTestBase(fixture)
{
    private async Task<byte[]> ExportAsync(HttpClient client, object? body = null)
    {
        var accepted = await OkAsync(await PostAsync(client, "/api/v1/system/export-all", body), HttpStatusCode.Accepted);
        var jobId = accepted["job_id"]!.GetValue<Guid>();
        await WithScopeAsync(sp => sp.GetRequiredService<ExportJobProcessor>().ProcessPendingAsync());
        var status = await OkAsync(await GetAsync(client, $"/api/v1/exports/{jobId}"));
        Assert.Equal("COMPLETED", status["status"]!.GetValue<string>());
        var file = await GetAsync(client, $"/api/v1/exports/{jobId}/download");
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        return await file.Content.ReadAsByteArrayAsync();
    }

    private static Dictionary<string, string> Unzip(byte[] bytes)
    {
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(bytes));
        return zip.Entries.Where(entry => entry.Length > 0 || !entry.FullName.EndsWith('/')).ToDictionary(entry => entry.FullName, entry =>
        {
            using var reader = new StreamReader(entry.Open());
            return reader.ReadToEnd();
        });
    }

    [Fact]
    public async Task ExportAll_ProducesOneCsvPerEntityWithManifestSchemaAndAssets_MatchingTheDatabase()
    {
        var (_, admin, asset) = await SeedBusinessAsync();
        var before = await RowCountsAsync();
        var zip = Unzip(await ExportAsync(admin));
        var manifest = JsonNode.Parse(zip["manifest.json"])!;
        var schema = JsonNode.Parse(zip["schema.json"])!;

        Assert.Equal(1, manifest["format_version"]!.GetValue<int>());
        Assert.NotNull(manifest["generated_at"]);
        var counts = manifest["counts"]!.AsObject();
        Assert.True(counts.Count > 20);
        foreach (var (entity, count) in counts)
        {
            // The export job itself is queued after the counts were taken.
            Assert.Equal(entity == "reporting.export_jobs" ? 1 : before[entity], count!.GetValue<long>());
            var csv = zip[$"data/{entity}.csv"];
            Assert.Equal(count.GetValue<long>(), CsvRecords(csv));
            Assert.NotNull(schema["entities"]![entity]!["columns"]);
        }

        foreach (var file in manifest["files"]!.AsArray())
        {
            var path = file!["path"]!.GetValue<string>();
            Assert.Equal(file["sha256"]!.GetValue<string>(), Sha256Hex(Encoding.UTF8.GetBytes(zip[path])).Length == 64 ? ShaOfEntry(zip, path) : string.Empty);
        }

        Assert.Contains(zip.Keys, name => name == $"assets/{asset.Sha256[..2]}/{asset.Id:N}");
        Assert.Contains("Café molido 500g", string.Join('\n', zip.Where(pair => pair.Key.StartsWith("data/catalog.", StringComparison.Ordinal)).Select(pair => pair.Value)));
        Assert.Equal(1, await AuditCountAsync("system.data.export_all.requested"));
        Assert.Equal("{}", await ScalarAsync<string>("SELECT params::text FROM reporting.export_jobs"));
    }

    [Fact]
    public async Task ExportAll_NeverContainsHashesTokensOrSecrets()
    {
        var (_, admin, _) = await SeedBusinessAsync();
        var role = $"svc-{Guid.NewGuid().ToString("N")[..8]}";
        Assert.Equal(HttpStatusCode.Created, (await admin.PostAsJsonAsync("/api/v1/roles", new { code = role, name = role, permissions = new[] { "users.read" } }, Json)).StatusCode);
        var bot = await admin.PostAsJsonAsync("/api/v1/users", new { username = $"bot-{role}", full_name = "Bot", is_service_account = true, roles = new[] { new { role_code = role } } }, Json);
        var botId = (await ReadAsync(bot))["id"]!.GetValue<Guid>();
        var key = await admin.PostAsJsonAsync("/api/v1/api-keys", new { name = "ERP", user_id = botId }, Json);
        Assert.Equal(HttpStatusCode.Created, key.StatusCode);
        var zip = Unzip(await ExportAsync(admin));
        var all = string.Join('\n', zip.Values);

        var secrets = new List<string>();
        foreach (var query in new[]
        {
            "SELECT password_hash FROM identity.users", "SELECT pin_hash FROM identity.users WHERE pin_hash IS NOT NULL", "SELECT secret_hash FROM identity.api_keys",
            "SELECT refresh_hash FROM identity.auth_sessions", "SELECT device_token_hash FROM organization.terminals",
        })
        {
            await using var connection = new NpgsqlConnection(Fixture.ConnectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(query, connection);
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                secrets.Add(reader.GetString(0));
            }
        }

        Assert.True(secrets.Count >= 5);
        Assert.All(secrets, secret => Assert.DoesNotContain(secret, all));
        Assert.DoesNotContain("$argon2", all);
        foreach (var (path, csv) in zip.Where(pair => pair.Key.EndsWith(".csv", StringComparison.Ordinal)))
        {
            var header = csv.Split('\n')[0].TrimStart('﻿');
            Assert.DoesNotMatch("hash|secret|salt|password|token", header.ToLowerInvariant());
        }

        foreach (var skipped in new[] { "platform.outbox", "platform.inbox", "platform.idempotency_keys", "identity.auth_sessions", "identity.override_tokens", "platform.audit_log" })
        {
            Assert.DoesNotContain($"data/{skipped}.csv", zip.Keys);
        }
    }

    [Fact]
    public async Task ExportAll_WithAPassword_IsEncryptedWithAes256GcmAndOnlyThePasswordOpensIt()
    {
        var (_, admin, _) = await SeedBusinessAsync();
        const string password = "a very long export passphrase";

        var bytes = await ExportAsync(admin, new { password });

        Assert.Equal("OPBK", Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.DoesNotContain("Café", Encoding.UTF8.GetString(bytes));
        using var header = new MemoryStream(bytes);
        var kdf = await ChunkedAesGcm.ReadKdfAsync(header, CancellationToken.None);
        Assert.NotNull(kdf);
        using var plain = new MemoryStream();
        await ChunkedAesGcm.DecryptAsync(new MemoryStream(bytes), plain, kdf.DeriveKey(password), CancellationToken.None);
        Assert.Contains("manifest.json", Unzip(plain.ToArray()).Keys);
        await Assert.ThrowsAsync<System.Security.Cryptography.AuthenticationTagMismatchException>(() => ChunkedAesGcm.DecryptAsync(new MemoryStream(bytes), new MemoryStream(), kdf.DeriveKey("not the password"), CancellationToken.None));
        Assert.Equal("{}", await ScalarAsync<string>("SELECT params::text FROM reporting.export_jobs"));
        Assert.DoesNotContain(password, await ScalarAsync<string>("SELECT string_agg(after::text, ' ') FROM platform.audit_log") ?? string.Empty);
    }

    [Fact]
    public async Task ExportAll_WithAShortPassword_IsRejected()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();

        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await FailureAsync(await PostAsync(admin, "/api/v1/system/export-all", new { password = "short" })));
    }

    [Fact]
    public async Task ExportAll_NeedsTheSensitivePermission_AndItsJobIsOnlyVisibleToTheRequester()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var cashier = await CreateCashierClientAsync();
        var exporter = CreateAuthenticatedClient("system.data.export_all");
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(cashier.Client, "/api/v1/system/export-all")).StatusCode);

        var accepted = await OkAsync(await PostAsync(admin, "/api/v1/system/export-all"), HttpStatusCode.Accepted);
        var jobId = accepted["job_id"]!.GetValue<Guid>();

        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(exporter, $"/api/v1/exports/{jobId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(cashier.Client, $"/api/v1/exports/{jobId}")).StatusCode);
        var own = await OkAsync(await PostAsync(exporter, "/api/v1/system/export-all"), HttpStatusCode.Accepted);
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(exporter, $"/api/v1/exports/{own["job_id"]!.GetValue<Guid>()}")).StatusCode);
    }

    private static string ShaOfEntry(Dictionary<string, string> zip, string path) => Sha256Hex(Encoding.UTF8.GetBytes(zip[path]));

    private static long CsvRecords(string csv)
    {
        long records = 0;
        var inQuotes = false;
        var lineHasContent = false;
        foreach (var character in csv)
        {
            if (character == '"')
            {
                inQuotes = !inQuotes;
            }

            if (character == '\n' && !inQuotes)
            {
                if (lineHasContent)
                {
                    records++;
                }

                lineHasContent = false;
            }
            else if (character != '\r')
            {
                lineHasContent = true;
            }
        }

        return lineHasContent ? records : records - 1;
    }
}
