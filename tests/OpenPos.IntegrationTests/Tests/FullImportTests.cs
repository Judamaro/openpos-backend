// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>OSS-05 <c>pos import-full</c>: an export-all bundle of installation A is loaded into a second, empty installation B.</summary>
[Collection(ApiCollection.Name)]
public sealed class FullImportTests(OpenPosFixture fixture) : PlatformTestBase(fixture), IDisposable
{
    private const string ExportPassword = "a very long export passphrase";
    private const string NewAdminPassword = "Granite-Velvet-Orchard-7740";
    private readonly List<string> _files = [];

    public void Dispose()
    {
        foreach (var file in _files.Where(File.Exists))
        {
            File.Delete(file);
        }
    }

    private async Task<string> ExportAsync(string? password = null)
    {
        var path = Path.Combine(Path.GetTempPath(), $"openpos-import-test-{Guid.NewGuid():N}.zip{(password is null ? string.Empty : ".enc")}");
        _files.Add(path);
        await WithScopeAsync(sp => sp.GetRequiredService<PlatformOperations>().ExportAllAsync(path, password, CancellationToken.None));
        return path;
    }

    private static Task<Result<ImportFullSummary>> ImportAsync(SecondInstallation target, string path, string? password = null, string admin = "importadmin") =>
        target.WithScopeAsync(sp => sp.GetRequiredService<PlatformOperations>().ImportFullAsync(path, password, admin, NewAdminPassword, CancellationToken.None));

    /// <summary>Rewrites the bundle: every entry passes through <paramref name="change"/>, which may alter or drop it.</summary>
    private string Rewrite(string path, Func<string, byte[], byte[]?> change)
    {
        var rewritten = Path.Combine(Path.GetTempPath(), $"openpos-import-test-{Guid.NewGuid():N}.zip");
        _files.Add(rewritten);
        using var source = ZipFile.OpenRead(path);
        using var target = ZipFile.Open(rewritten, ZipArchiveMode.Create);
        foreach (var entry in source.Entries)
        {
            using var buffer = new MemoryStream();
            using (var stream = entry.Open())
            {
                stream.CopyTo(buffer);
            }

            if (change(entry.FullName, buffer.ToArray()) is { } content)
            {
                using var created = target.CreateEntry(entry.FullName).Open();
                created.Write(content);
            }
        }

        return rewritten;
    }

    private static JsonNode ManifestOf(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        using var stream = zip.GetEntry("manifest.json")!.Open();
        return JsonNode.Parse(stream)!;
    }

    private async Task<(string Bundle, TestUser Cashier, StoredAsset Asset)> BuildSourceAsync(string? password = null)
    {
        var (_, _, asset) = await SeedBusinessAsync();
        var cashier = await CreateUserAsync("cajero", "cajera-ana");
        var bundle = await ExportAsync(password);
        return (bundle, cashier, asset);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ImportFull_IntoAnEmptyInstallation_LoadsEveryEntityAndTheAssetsAndTheNewAdminCanLogIn(bool encrypted)
    {
        var (bundle, _, asset) = await BuildSourceAsync(encrypted ? ExportPassword : null);
        var manifest = ManifestOf(encrypted ? Rewrite(await DecryptedAsync(bundle), (_, content) => content) : bundle);
        await using var target = await SecondInstallation.CreateAsync(Fixture);

        var result = await ImportAsync(target, bundle, encrypted ? ExportPassword : null);

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Detail : null);
        var counts = await target.RowCountsAsync();
        foreach (var (entity, count) in manifest["counts"]!.AsObject())
        {
            // API keys are never imported; the new administrator is one more user with one more role assignment.
            var expected = entity switch
            {
                "identity.api_keys" => 0,
                "identity.users" or "identity.user_roles" => count!.GetValue<long>() + 1,
                _ => count!.GetValue<long>(),
            };
            Assert.True(expected == counts[entity], $"{entity}: expected {expected}, found {counts[entity]}");
        }

        Assert.Equal(result.Value.Rows, manifest["counts"]!.AsObject().Where(pair => pair.Key != "identity.api_keys").Sum(pair => pair.Value!.GetValue<long>()));
        Assert.True(await target.ScalarAsync<long>("SELECT count(*) FROM catalog.products") >= 2);
        Assert.True(await target.ScalarAsync<long>("SELECT count(*) FROM sales.sales") >= 2);
        Assert.Equal("true", await target.ScalarAsync<string>("SELECT value FROM platform.system_state WHERE key = 'setup_completed'"));
        var importedAsset = Path.Combine(target.Factory.AssetsPath, asset.Sha256[..2], asset.Id.ToString("N"));
        Assert.Equal(asset.Sha256, Sha256Hex(await File.ReadAllBytesAsync(importedAsset)));

        var admin = await LoginOnAsync(target, "importadmin", NewAdminPassword);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/v1/users")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/v1/products")).StatusCode);
        Assert.NotEqual("true", await target.ScalarAsync<string>("SELECT value FROM platform.system_state WHERE key = 'maintenance_mode'"));
    }

    [Fact]
    public async Task ImportFull_AnImportedUser_CannotLogInWithTheOldPasswordUntilAnAdministratorResetsIt()
    {
        var (bundle, cashier, _) = await BuildSourceAsync();
        await using var target = await SecondInstallation.CreateAsync(Fixture);
        Assert.True((await ImportAsync(target, bundle)).IsSuccess);
        var client = target.NewClient();

        var denied = await client.PostAsJsonAsync("/api/v1/auth/login", new { username = cashier.Username, password = cashier.Password }, Json);

        Assert.Equal((HttpStatusCode.Unauthorized, "PASSWORD_RESET_REQUIRED"), await FailureAsync(denied));
        Assert.StartsWith("!imported:", await target.ScalarAsync<string>($"SELECT password_hash FROM identity.users WHERE username = '{cashier.Username}'"));
        Assert.True(await target.ScalarAsync<bool>($"SELECT must_change_password FROM identity.users WHERE username = '{cashier.Username}'"));
        Assert.Null(await target.ScalarAsync<string>($"SELECT pin_hash FROM identity.users WHERE username = '{cashier.Username}'"));
        var admin = await LoginOnAsync(target, "importadmin", NewAdminPassword);

        var reset = await OkAsync(await admin.PostAsJsonAsync($"/api/v1/users/{cashier.Id}/reset-password", new { }, Json));
        var temporary = reset["temporary_password"]!.GetValue<string>();

        var logged = await LoginOnAsync(target, cashier.Username, temporary);
        Assert.Equal(HttpStatusCode.OK, (await logged.GetAsync("/api/v1/me/permissions")).StatusCode);
        Assert.NotEqual("PASSWORD_RESET_REQUIRED", await CodeOf(await client.PostAsJsonAsync("/api/v1/auth/login", new { username = cashier.Username, password = "wrong" }, Json)));
    }

    [Fact]
    public async Task ImportFull_KeepsTheAuditChainValid_AndRecordsOneImportEntryAndEvent()
    {
        var (bundle, _, _) = await BuildSourceAsync();
        await using var target = await SecondInstallation.CreateAsync(Fixture);
        var before = await target.ScalarAsync<long>("SELECT count(*) FROM platform.audit_log");

        var result = await ImportAsync(target, bundle);

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Detail : null);
        var verification = await target.WithScopeAsync(sp => sp.GetRequiredService<IAuditChainVerifier>().VerifyAsync());
        Assert.True(verification.Valid, $"chain broken at {verification.FirstBrokenId}");
        Assert.Equal(1, await target.ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'system.data.imported'"));
        Assert.Equal(result.Value.AdministratorId, await target.ScalarAsync<Guid>("SELECT actor_id FROM platform.audit_log WHERE action = 'system.data.imported'"));
        Assert.Equal(before + 2, await target.ScalarAsync<long>("SELECT count(*) FROM platform.audit_log"));
        Assert.Contains("source_core_version", await target.ScalarAsync<string>("SELECT after::text FROM platform.audit_log WHERE action = 'system.data.imported'"));
        Assert.Equal(1, await target.ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'system.data_imported'"));
        var admin = await LoginOnAsync(target, "importadmin", NewAdminPassword);
        Assert.True((await OkAsync(await admin.GetAsync("/api/v1/audit/verify")))["valid"]!.GetValue<bool>());
    }

    [Fact]
    public async Task ImportFull_WithAWrongOrMissingPassword_IsRefusedAndChangesNothing()
    {
        var (bundle, _, _) = await BuildSourceAsync(ExportPassword);
        await using var target = await SecondInstallation.CreateAsync(Fixture);

        var wrong = await ImportAsync(target, bundle, "not the password");
        var missing = await ImportAsync(target, bundle);

        Assert.Equal("DECRYPTION_FAILED", wrong.Error.Code);
        Assert.Equal("DECRYPTION_FAILED", missing.Error.Code);
        Assert.Equal(0, await target.ScalarAsync<long>("SELECT count(*) FROM catalog.products"));
        Assert.Equal(0, await target.ScalarAsync<long>("SELECT count(*) FROM identity.users"));
    }

    [Fact]
    public async Task ImportFull_IntoAnInstallationThatAlreadyHasData_IsRefused()
    {
        var (bundle, _, _) = await BuildSourceAsync();
        var before = await RowCountsAsync();

        // The source itself is the non-fresh target: setup completed, products, sales and customers.
        var sameInstallation = await WithScopeAsync(sp => sp.GetRequiredService<PlatformOperations>().ImportFullAsync(bundle, null, "importadmin", NewAdminPassword, CancellationToken.None));

        Assert.Equal("IMPORT_TARGET_NOT_FRESH", sameInstallation.Error.Code);
        Assert.Equal(before, await RowCountsAsync());
        await using var target = await SecondInstallation.CreateAsync(Fixture);
        Assert.True((await ImportAsync(target, bundle)).IsSuccess);
        var twice = await ImportAsync(target, bundle, admin: "another");
        Assert.Equal("IMPORT_TARGET_NOT_FRESH", twice.Error.Code);
    }

    [Fact]
    public async Task ImportFull_WithATamperedFile_IsRefusedWithAChecksumMismatchAndChangesNothing()
    {
        var (bundle, _, _) = await BuildSourceAsync();
        var tampered = Rewrite(bundle, (name, content) => name == "data/catalog.products.csv" ? Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(content).Replace("Café", "Cafe", StringComparison.Ordinal)) : content);
        await using var target = await SecondInstallation.CreateAsync(Fixture);

        var result = await ImportAsync(target, tampered);

        Assert.Equal("BACKUP_CHECKSUM_MISMATCH", result.Error.Code);
        Assert.Equal(0, await target.ScalarAsync<long>("SELECT count(*) FROM catalog.products"));
        Assert.Equal(0, await target.ScalarAsync<long>("SELECT count(*) FROM identity.users"));
        Assert.NotEqual("true", await target.ScalarAsync<string>("SELECT value FROM platform.system_state WHERE key = 'setup_completed'"));
    }

    [Fact]
    public async Task ImportFull_WithAFileThatTheManifestDoesNotList_OrAMissingOne_IsRefused()
    {
        var (bundle, _, _) = await BuildSourceAsync();
        var extra = Rewrite(bundle, (name, content) => content);
        using (var zip = ZipFile.Open(extra, ZipArchiveMode.Update))
        {
            using var stream = zip.CreateEntry("data/platform.audit_log.csv").Open();
            stream.Write("id\n"u8);
        }

        var missing = Rewrite(bundle, (name, content) => name == "data/catalog.products.csv" ? null : content);
        await using var target = await SecondInstallation.CreateAsync(Fixture);

        Assert.Equal("BACKUP_INCOMPATIBLE", (await ImportAsync(target, extra)).Error.Code);
        Assert.Equal("BACKUP_INCOMPATIBLE", (await ImportAsync(target, missing)).Error.Code);
        Assert.Equal(0, await target.ScalarAsync<long>("SELECT count(*) FROM identity.users"));
    }

    [Fact]
    public async Task ImportFull_WithAColumnThatTheStructureDoesNotHave_IsRefused()
    {
        var (bundle, _, _) = await BuildSourceAsync();
        await using var target = await SecondInstallation.CreateAsync(Fixture);
        var renamed = RewriteWithManifest(bundle, "data/catalog.products.csv", header => "extra_column," + header);

        var result = await ImportAsync(target, renamed);

        Assert.Equal("BACKUP_INCOMPATIBLE", result.Error.Code);
        Assert.Contains("extra_column", result.Error.Detail);
    }

    [Fact]
    public async Task ImportFull_OfABundleFromANewerCore_IsRefused()
    {
        var (bundle, _, _) = await BuildSourceAsync();
        var newer = Rewrite(bundle, (name, content) =>
        {
            if (name != "manifest.json")
            {
                return content;
            }

            var manifest = JsonNode.Parse(content)!;
            manifest["core_version"] = "999.0.0";
            return JsonSerializer.SerializeToUtf8Bytes(manifest);
        });
        await using var target = await SecondInstallation.CreateAsync(Fixture);

        var result = await ImportAsync(target, newer);

        Assert.Equal("BACKUP_NEWER_THAN_CORE", result.Error.Code);
        Assert.Equal(0, await target.ScalarAsync<long>("SELECT count(*) FROM catalog.products"));
    }

    [Fact]
    public async Task ImportFull_WithAWeakAdministratorPassword_IsRefusedBeforeAnythingIsLoaded()
    {
        var (bundle, _, _) = await BuildSourceAsync();
        await using var target = await SecondInstallation.CreateAsync(Fixture);

        var result = await target.WithScopeAsync(sp => sp.GetRequiredService<PlatformOperations>().ImportFullAsync(bundle, null, "importadmin", "short", CancellationToken.None));

        Assert.True(result.IsFailure);
        Assert.Equal(0, await target.ScalarAsync<long>("SELECT count(*) FROM catalog.products"));
    }

    [Fact]
    public async Task ImportFull_WhenTheAdministratorUsernameExistsInTheBundle_TakesThatUserOver()
    {
        var (bundle, _, _) = await BuildSourceAsync();
        var existing = (await CompleteSetupAsync()).AdminUsername;
        await using var target = await SecondInstallation.CreateAsync(Fixture);

        var result = await ImportAsync(target, bundle, admin: existing);

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Detail : null);
        Assert.Equal(1, await target.ScalarAsync<long>($"SELECT count(*) FROM identity.users WHERE username = '{existing}'"));
        Assert.False(await target.ScalarAsync<bool>($"SELECT must_change_password FROM identity.users WHERE username = '{existing}'"));
        Assert.Equal(HttpStatusCode.OK, (await (await LoginOnAsync(target, existing, NewAdminPassword)).GetAsync("/api/v1/users")).StatusCode);
    }

    /// <summary>An identity provisioning whose administrator upsert fails: the import has loaded everything by then, so the failure must roll all of it back.</summary>
    private sealed class FailingUpsertProvisioning : IIdentityProvisioning
    {
        public Task<Result<ProvisionedUser>> CreateInitialAdminAsync(CreateInitialAdminRequest request, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Result> ValidateAdministratorAsync(UpsertAdministratorRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success());

        public Task<Result<ProvisionedUser>> UpsertAdministratorAsync(UpsertAdministratorRequest request, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("injected failure after the load");
    }

    private static async Task AssertTargetUntouchedAsync(SecondInstallation target, string? assetFile = null)
    {
        Assert.Equal(0, await target.ScalarAsync<long>("SELECT count(*) FROM catalog.products"));
        Assert.Equal(0, await target.ScalarAsync<long>("SELECT count(*) FROM identity.users"));
        Assert.Equal(0, await target.ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'system.data.imported'"));
        Assert.Equal(0, await target.ScalarAsync<long>("SELECT count(*) FROM platform.outbox WHERE type = 'system.data_imported'"));
        Assert.NotEqual("true", await target.ScalarAsync<string>("SELECT value FROM platform.system_state WHERE key = 'maintenance_mode'"));
        Assert.Empty(Directory.Exists(target.Factory.AssetsPath) ? Directory.GetFileSystemEntries(target.Factory.AssetsPath, ".import-staging-*") : []);
        if (assetFile is not null)
        {
            Assert.False(File.Exists(assetFile));
        }
    }

    [Fact]
    public async Task ImportFull_WhenTheFinishFailsAfterTheLoad_RollsEverythingBackAndPublishesNoAssets()
    {
        var (bundle, _, asset) = await BuildSourceAsync();
        await using var target = await SecondInstallation.CreateAsync(Fixture);
        var assetFile = Path.Combine(target.Factory.AssetsPath, asset.Sha256[..2], asset.Id.ToString("N"));
        using var failing = target.Factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IIdentityProvisioning>();
            services.AddScoped<IIdentityProvisioning, FailingUpsertProvisioning>();
        }));

        Result<ImportFullSummary> result;
        await using (var scope = failing.Services.CreateAsyncScope())
        {
            result = await scope.ServiceProvider.GetRequiredService<PlatformOperations>().ImportFullAsync(bundle, null, "importadmin", NewAdminPassword, CancellationToken.None);
        }

        Assert.True(result.IsFailure);
        Assert.Contains("injected failure", result.Error.Detail);
        await AssertTargetUntouchedAsync(target, assetFile);
        Assert.NotEqual("true", await target.ScalarAsync<string>("SELECT value FROM platform.system_state WHERE key = 'setup_completed'"));

        var retry = await ImportAsync(target, bundle);

        Assert.True(retry.IsSuccess, retry.IsFailure ? retry.Error.Detail : null);
        Assert.True(File.Exists(assetFile));
        Assert.Empty(Directory.GetFileSystemEntries(target.Factory.AssetsPath, ".import-staging-*"));
    }

    [Fact]
    public async Task ImportFull_WhenSetupCompletesWhileItWaitsForTheSetupLock_IsRefusedAfterTheRecheck()
    {
        var (bundle, _, asset) = await BuildSourceAsync();
        await using var target = await SecondInstallation.CreateAsync(Fixture);
        var assetFile = Path.Combine(target.Factory.AssetsPath, asset.Sha256[..2], asset.Id.ToString("N"));

        // A setup wizard in flight: it holds the setup lock and completes the setup, but its transaction has not committed yet.
        await using var wizard = new NpgsqlConnection(target.OwnerConnectionString);
        await wizard.OpenAsync();
        await using var transaction = await wizard.BeginTransactionAsync();
        await using (var lockCommand = new NpgsqlCommand($"SELECT pg_advisory_xact_lock({SetupLock.Key})", wizard, transaction))
        {
            await lockCommand.ExecuteNonQueryAsync();
        }

        var importing = ImportAsync(target, bundle);
        await Task.Delay(TimeSpan.FromSeconds(2));
        Assert.False(importing.IsCompleted, "the import must wait for the setup lock");

        await using (var complete = new NpgsqlCommand("INSERT INTO platform.system_state (key, value, updated_at) VALUES ('setup_completed', 'true', now()) ON CONFLICT (key) DO UPDATE SET value = 'true'", wizard, transaction))
        {
            await complete.ExecuteNonQueryAsync();
        }

        await transaction.CommitAsync();
        var result = await importing;

        Assert.Equal("IMPORT_TARGET_NOT_FRESH", result.Error.Code);
        Assert.Equal(0, await target.ScalarAsync<long>("SELECT count(*) FROM catalog.products"));
        Assert.Equal(0, await target.ScalarAsync<long>("SELECT count(*) FROM identity.users"));
        Assert.Equal("true", await target.ScalarAsync<string>("SELECT value FROM platform.system_state WHERE key = 'setup_completed'"));
        Assert.NotEqual("true", await target.ScalarAsync<string>("SELECT value FROM platform.system_state WHERE key = 'maintenance_mode'"));
        Assert.False(File.Exists(assetFile));
        Assert.Empty(Directory.Exists(target.Factory.AssetsPath) ? Directory.GetFileSystemEntries(target.Factory.AssetsPath, ".import-staging-*") : []);
    }

    [Theory]
    [InlineData("assets/../escaped.bin")]
    [InlineData("assets/a/../../escaped.bin")]
    [InlineData("assets/ab//escaped.bin")]
    [InlineData("assets/./escaped.bin")]
    public async Task ImportFull_WithAnAssetPathThatLeavesTheAssetFolder_IsRefusedBeforeAnythingChanges(string assetPath)
    {
        var (bundle, _, _) = await BuildSourceAsync();
        var content = "not an asset"u8.ToArray();
        var tampered = Rewrite(bundle, (name, bytes) =>
        {
            if (name != "manifest.json")
            {
                return bytes;
            }

            var manifest = JsonNode.Parse(bytes)!;
            manifest["files"]!.AsArray().Add(new JsonObject { ["path"] = assetPath, ["entity"] = null, ["rows"] = null, ["bytes"] = content.Length, ["sha256"] = Sha256Hex(content) });
            return JsonSerializer.SerializeToUtf8Bytes(manifest);
        });
        using (var zip = ZipFile.Open(tampered, ZipArchiveMode.Update))
        {
            using var stream = zip.CreateEntry(assetPath).Open();
            stream.Write(content);
        }

        await using var target = await SecondInstallation.CreateAsync(Fixture);

        var result = await ImportAsync(target, tampered);

        Assert.Equal("BACKUP_INCOMPATIBLE", result.Error.Code);
        Assert.Contains(assetPath, result.Error.Detail);
        Assert.Equal(0, await target.ScalarAsync<long>("SELECT count(*) FROM catalog.products"));
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(target.Factory.AssetsPath)!, "escaped.bin")));
    }

    private static async Task<HttpClient> LoginOnAsync(SecondInstallation target, string username, string password)
    {
        var client = target.NewClient();
        var response = await client.PostAsJsonAsync("/api/v1/auth/login", new { username, password }, Json);
        Assert.True(HttpStatusCode.OK == response.StatusCode, await response.Content.ReadAsStringAsync());
        var token = JsonNode.Parse(await response.Content.ReadAsStringAsync())!["access_token"]!.GetValue<string>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    /// <summary>Decrypts an encrypted bundle to a plain ZIP (for reading its manifest in the test).</summary>
    private async Task<string> DecryptedAsync(string encrypted)
    {
        var plain = Path.Combine(Path.GetTempPath(), $"openpos-import-test-{Guid.NewGuid():N}.zip");
        _files.Add(plain);
        await using var input = File.OpenRead(encrypted);
        var kdf = await ChunkedAesGcm.ReadKdfAsync(input, CancellationToken.None);
        input.Position = 0;
        await using var output = File.Create(plain);
        await ChunkedAesGcm.DecryptAsync(input, output, kdf!.DeriveKey(ExportPassword), CancellationToken.None);
        return plain;
    }

    /// <summary>Changes the header line of a data file and keeps the manifest consistent (size and checksum), so only the column check can refuse it.</summary>
    private string RewriteWithManifest(string path, string entryName, Func<string, string> changeHeader)
    {
        string? newSha = null;
        long newBytes = 0;
        var step = Rewrite(path, (name, content) =>
        {
            if (name != entryName)
            {
                return content;
            }

            var text = Encoding.UTF8.GetString(content);
            var newline = text.IndexOf('\n', StringComparison.Ordinal);
            var changed = Encoding.UTF8.GetBytes(changeHeader(text[..newline]) + text[newline..]);
            newSha = Sha256Hex(changed);
            newBytes = changed.Length;
            return changed;
        });
        return Rewrite(step, (name, content) =>
        {
            if (name != "manifest.json")
            {
                return content;
            }

            var manifest = JsonNode.Parse(content)!;
            var file = manifest["files"]!.AsArray().Single(candidate => candidate!["path"]!.GetValue<string>() == entryName)!;
            file["sha256"] = newSha;
            file["bytes"] = newBytes;
            return JsonSerializer.SerializeToUtf8Bytes(manifest);
        });
    }
}
