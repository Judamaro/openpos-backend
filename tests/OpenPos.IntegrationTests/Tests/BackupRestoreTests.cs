// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>SEG-02: the full cycle (backup, lose everything, restore), the guards of the restore endpoint, maintenance mode and the migrations check.</summary>
[Collection(ApiCollection.Name)]
public sealed class BackupRestoreTests(OpenPosFixture fixture) : PlatformTestBase(fixture)
{
    private const string Phrase = "RESTAURAR";

    private Task<HttpResponseMessage> RestoreAsync(HttpClient client, Guid backupId, string password, string confirmation = Phrase) =>
        PostAsync(client, $"/api/v1/backups/{backupId}/restore", new { password, confirmation });

    [Fact]
    public async Task FullCycle_BackupWipeRestore_BringsBackEveryTableTheAssetsAndAValidAuditChain()
    {
        var (_, admin, asset) = await SeedBusinessAsync();
        var assetBytes = await File.ReadAllBytesAsync(Path.Combine(Fixture.Factory.AssetsPath, asset.Sha256[..2], asset.Id.ToString("N")));
        var before = await RowCountsAsync();
        var chainBefore = await WithScopeAsync(sp => sp.GetRequiredService<IAuditChainVerifier>().VerifyAsync());
        Assert.True(chainBefore.Valid);
        Assert.True(before["sales.sales"] >= 2 && before["platform.audit_log"] >= 5 && before["identity.users"] >= 2);

        var backup = await TakeBackupAsync(admin);
        var file = FileOf(backup);
        await WipeEverythingAsync();
        Assert.All((await RowCountsAsync()).Where(pair => pair.Key != "platform.backups"), pair => Assert.Equal(0, pair.Value));

        var result = await RestoreFileAsync(file);

        Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Detail : null);
        var after = await RowCountsAsync();
        foreach (var (table, count) in before)
        {
            // The restore itself appends its own audit entry and its system.restored event; everything else is exactly what the backup captured.
            var expected = table switch
            {
                "platform.audit_log" => count + 1,
                "platform.outbox" => count + 1,
                _ => count,
            };
            Assert.True(expected == after[table], $"{table}: expected {expected}, found {after[table]}");
        }

        var restoredAsset = Path.Combine(Fixture.Factory.AssetsPath, asset.Sha256[..2], asset.Id.ToString("N"));
        Assert.Equal(Sha256Hex(assetBytes), Sha256Hex(await File.ReadAllBytesAsync(restoredAsset)));
        Assert.Equal(asset.Sha256, Sha256Hex(await File.ReadAllBytesAsync(restoredAsset)));
        var chain = await WithScopeAsync(sp => sp.GetRequiredService<IAuditChainVerifier>().VerifyAsync());
        Assert.True(chain.Valid, $"chain broken at {chain.FirstBrokenId}");
        Assert.Equal(chainBefore.EntriesChecked + 1, chain.EntriesChecked);
        Assert.Equal(1, await AuditCountAsync("system.restore.completed"));
        Assert.Equal(1, await OutboxCountAsync("system.restored"));
        Assert.Equal(1, await ScalarAsync<long>("SELECT count(*) FROM platform.backups WHERE kind = 'PRE_RESTORE' AND status = 'COMPLETED'"));
        Assert.Equal(result.Value.PreRestoreBackupId, await ScalarAsync<Guid>("SELECT id FROM platform.backups WHERE kind = 'PRE_RESTORE'"));
        Assert.False(await MaintenanceAsync());
    }

    [Fact]
    public async Task FullCycle_AfterTheRestore_TheApplicationWorksAndTheAuditSequenceContinues()
    {
        var (_, admin, _) = await SeedBusinessAsync();
        var backup = await TakeBackupAsync(admin);
        await WipeEverythingAsync();
        Assert.True((await RestoreFileAsync(FileOf(backup))).IsSuccess);

        // The restored session and users work, new rows get fresh sequence values, and the chain keeps verifying.
        var users = await GetAsync(admin, "/api/v1/users");
        var created = await CreateUserAsync("cajero", "after-restore");

        Assert.Equal(HttpStatusCode.OK, users.StatusCode);
        Assert.NotEqual(Guid.Empty, created.Id);
        Assert.True((await WithScopeAsync(sp => sp.GetRequiredService<IAuditChainVerifier>().VerifyAsync())).Valid);
    }

    [Fact]
    public async Task RestoreFile_WithAWrongKey_FailsWithDecryptionFailedAndChangesNothing()
    {
        var (_, admin, _) = await SeedBusinessAsync();
        var backup = await TakeBackupAsync(admin);
        var before = await RowCountsAsync();
        var wrong = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));

        var result = await RestoreFileAsync(FileOf(backup), wrong);

        Assert.True(result.IsFailure);
        Assert.Equal(ErrorCodes.DecryptionFailed, result.Error.Code);
        Assert.Equal(before, await RowCountsAsync());
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM platform.backups WHERE kind = 'PRE_RESTORE'"));
        Assert.False(await MaintenanceAsync());
    }

    [Fact]
    public async Task RestoreFile_WithAKeyThatIsNotAValidAes256Key_ReportsTheMissingConfiguration()
    {
        var (_, admin, _) = await SeedBusinessAsync();
        var backup = await TakeBackupAsync(admin);

        var result = await RestoreFileAsync(FileOf(backup), "not-a-key");

        Assert.Equal(ErrorCodes.BackupNotConfigured, result.Error.Code);
    }

    [Fact]
    public async Task RestoreFile_OfAFileThatDoesNotExist_IsNotFound()
    {
        await CompleteSetupAsync();

        var result = await RestoreFileAsync(Path.Combine(BackupsPath, "missing.opbak"));

        Assert.Equal(ErrorCodes.NotFound, result.Error.Code);
    }

    [Fact]
    public async Task RestoreFile_OfATamperedFile_FailsAuthenticationBeforeTouchingTheDatabase()
    {
        var (_, admin, _) = await SeedBusinessAsync();
        var backup = await TakeBackupAsync(admin);
        var bytes = await File.ReadAllBytesAsync(FileOf(backup));
        bytes[bytes.Length / 2] ^= 0xFF;
        var tampered = Path.Combine(BackupsPath, "tampered-" + Guid.NewGuid().ToString("N") + ".opbak");
        await File.WriteAllBytesAsync(tampered, bytes);
        var before = await RowCountsAsync();

        var result = await RestoreFileAsync(tampered);

        Assert.Equal(ErrorCodes.DecryptionFailed, result.Error.Code);
        Assert.Equal(before, await RowCountsAsync());
    }

    [Fact]
    public async Task RestoreEndpoint_RevertsDataChangedAfterTheBackupAndLeavesMaintenanceMode()
    {
        var (setup, admin, _) = await SeedBusinessAsync();
        var backup = await TakeBackupAsync(admin);
        var backupId = backup["id"]!.GetValue<Guid>();
        var usersAtBackup = await ScalarAsync<long>("SELECT count(*) FROM identity.users");
        await CreateUserAsync("cajero", "hired-after-the-backup");
        await ExecuteSqlAsync("UPDATE organization.business_settings SET legal_name = 'Nombre Cambiado SAS'");

        var response = await RestoreAsync(admin, backupId, setup.AdminPassword);

        var body = await OkAsync(response);
        Assert.Equal(usersAtBackup, await ScalarAsync<long>("SELECT count(*) FROM identity.users"));
        Assert.Equal("Tienda de Prueba SAS", await ScalarAsync<string>("SELECT legal_name FROM organization.business_settings"));
        Assert.Equal(backup["file_name"]!.GetValue<string>(), body["backup_file"]!.GetValue<string>());
        Assert.True(body["tables"]!.GetValue<int>() > 20);
        Assert.False(body["migrations_applied"]!.GetValue<bool>());
        Assert.NotNull(body["pre_restore_backup_id"]);
        Assert.False(await MaintenanceAsync());

        // The administrator's own session survived (it was part of the backup), and the safety copy of the replaced state exists and can be downloaded.
        var list = await OkAsync(await GetAsync(admin, "/api/v1/backups"));
        var preRestore = list["data"]!.AsArray().Single(item => item!["kind"]!.GetValue<string>() == "PRE_RESTORE")!;
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(admin, $"/api/v1/backups/{preRestore["id"]!.GetValue<Guid>()}/download")).StatusCode);
        Assert.Equal(1, await OutboxCountAsync("system.restored"));
    }

    [Fact]
    public async Task RestoreEndpoint_WithAWrongPassword_Is401AndChangesNothing()
    {
        var (_, admin, _) = await SeedBusinessAsync();
        var backup = await TakeBackupAsync(admin);
        var before = await RowCountsAsync();

        var response = await RestoreAsync(admin, backup["id"]!.GetValue<Guid>(), "not-the-password-at-all");

        Assert.Equal((HttpStatusCode.Unauthorized, "INVALID_CREDENTIALS"), await FailureAsync(response));
        Assert.Equal(before["sales.sales"], (await RowCountsAsync())["sales.sales"]);
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM platform.backups WHERE kind = 'PRE_RESTORE'"));
        Assert.Equal(1, await AuditCountAsync("system.backup.restore_denied"));
    }

    [Theory]
    [InlineData("restaurar")]
    [InlineData("")]
    [InlineData("RESTORE")]
    public async Task RestoreEndpoint_WithoutTheConfirmationPhrase_IsRejected(string phrase)
    {
        var (setup, admin, _) = await SeedBusinessAsync();
        var backup = await TakeBackupAsync(admin);

        var response = await RestoreAsync(admin, backup["id"]!.GetValue<Guid>(), setup.AdminPassword, phrase);

        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await FailureAsync(response));
    }

    [Fact]
    public async Task RestoreEndpoint_OfABackupWithMigrationsTheCodeDoesNotKnow_IsBackupNewerThanCore()
    {
        var (setup, admin, _) = await SeedBusinessAsync();
        var backup = await TakeBackupAsync(admin);
        await ExecuteSqlAsync("UPDATE platform.backups SET schema_version = jsonb_set(schema_version, '{platform}', schema_version->'platform' || '\"29991231000000_FromTheFuture\"'::jsonb)");
        var before = await RowCountsAsync();

        var response = await RestoreAsync(admin, backup["id"]!.GetValue<Guid>(), setup.AdminPassword);

        var (status, code) = await FailureAsync(response);
        Assert.Equal((HttpStatusCode.Conflict, "BACKUP_NEWER_THAN_CORE"), (status, code));
        Assert.Equal(before["sales.sales"], (await RowCountsAsync())["sales.sales"]);
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM platform.backups WHERE kind = 'PRE_RESTORE'"));
    }

    [Fact]
    public async Task RestoreEndpoint_OfABackupFileModifiedAfterTheFact_IsBackupChecksumMismatch()
    {
        var (setup, admin, _) = await SeedBusinessAsync();
        var backup = await TakeBackupAsync(admin);
        await using (var file = new FileStream(FileOf(backup), FileMode.Append, FileAccess.Write))
        {
            await file.WriteAsync(new byte[] { 1, 2, 3 });
        }

        var response = await RestoreAsync(admin, backup["id"]!.GetValue<Guid>(), setup.AdminPassword);

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BACKUP_CHECKSUM_MISMATCH"), await FailureAsync(response));
    }

    [Fact]
    public async Task RestoreEndpoint_OfABackupWhoseFileIsGone_IsNotFound()
    {
        var (setup, admin, _) = await SeedBusinessAsync();
        var backup = await TakeBackupAsync(admin);
        File.Delete(FileOf(backup));

        var response = await RestoreAsync(admin, backup["id"]!.GetValue<Guid>(), setup.AdminPassword);

        Assert.Equal((HttpStatusCode.NotFound, "NOT_FOUND"), await FailureAsync(response));
    }

    [Fact]
    public async Task RestoreEndpoint_WhileABackupRuns_IsBackupInProgress()
    {
        var (setup, admin, _) = await SeedBusinessAsync();
        var backup = await TakeBackupAsync(admin);
        await using var held = await BackupLock.TryAcquireAsync(Services.GetRequiredService<NpgsqlDataSource>(), CancellationToken.None);

        var response = await RestoreAsync(admin, backup["id"]!.GetValue<Guid>(), setup.AdminPassword);

        Assert.Equal((HttpStatusCode.Conflict, "BACKUP_IN_PROGRESS"), await FailureAsync(response));
    }

    [Fact]
    public async Task MaintenanceMode_AnswersEverythingButTheHealthChecksWith503()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var maintenance = Services.GetRequiredService<IMaintenanceSwitch>();
        await maintenance.SetAsync(true, CancellationToken.None);
        try
        {
            var blocked = await admin.GetAsync("/api/v1/users");
            var anonymous = await NewClient().GetAsync("/api/v1/setup/status");
            var live = await NewClient().GetAsync("/health/live");
            var ready = await NewClient().GetAsync("/health/ready");

            Assert.Equal((HttpStatusCode.ServiceUnavailable, "MAINTENANCE_MODE"), await FailureAsync(blocked));
            Assert.Equal("30", blocked.Headers.RetryAfter!.Delta!.Value.TotalSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Assert.Equal(HttpStatusCode.ServiceUnavailable, anonymous.StatusCode);
            Assert.Equal(HttpStatusCode.OK, live.StatusCode);
            Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        }
        finally
        {
            await maintenance.SetAsync(false, CancellationToken.None);
        }

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/v1/users")).StatusCode);
    }

    [Fact]
    public async Task Restore_TheMaintenanceFlagIsOnWhileTheTablesAreReplacedAndOffAfterwards()
    {
        var (_, admin, _) = await SeedBusinessAsync();
        var backup = await TakeBackupAsync(admin);
        var started = DateTime.UtcNow.AddSeconds(-1);

        var result = await RestoreFileAsync(FileOf(backup));

        // The flag row is written (on, then off) by the restore itself and survives the reload of system_state.
        Assert.True(result.IsSuccess);
        Assert.Equal("false", await ScalarAsync<string>("SELECT value FROM platform.system_state WHERE key = 'maintenance_mode'"));
        Assert.True(await ScalarAsync<DateTime>("SELECT updated_at FROM platform.system_state WHERE key = 'maintenance_mode'") > started);
        Assert.False(await MaintenanceAsync());
    }

    [Fact]
    public async Task Restore_IntoAFreshDatabaseWithoutTheAPI_RestoresTheSetupFlag()
    {
        var (_, admin, _) = await SeedBusinessAsync();
        var backup = await TakeBackupAsync(admin);
        await WipeEverythingAsync();
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM platform.system_state"));

        var result = await RestoreFileAsync(FileOf(backup));

        Assert.True(result.IsSuccess);
        Assert.Equal("true", await ScalarAsync<string>("SELECT value FROM platform.system_state WHERE key = 'setup_completed'"));
        Assert.Equal(HttpStatusCode.OK, (await NewClient().GetAsync("/api/v1/setup/status")).StatusCode);
    }

    [Fact]
    public async Task BackupManifest_ListsEveryTableWithItsRowCountAndChecksum()
    {
        var (_, admin, asset) = await SeedBusinessAsync();
        await GetAsync(admin, "/api/v1/settings/backups");
        var counts = await RowCountsAsync();
        var backup = await TakeBackupAsync(admin);
        var key = Convert.FromBase64String(OpenPosApiFactory.BackupEncryptionKey);

        await using var opened = await OpenedBackup.OpenAsync(FileOf(backup), key, BackupsPath, CancellationToken.None);

        Assert.Equal(1, opened.Manifest.FormatVersion);
        Assert.Equal(counts.Count, opened.Manifest.Tables.Count);
        foreach (var table in opened.Manifest.Tables)
        {
            Assert.Equal(counts[$"{table.Schema}.{table.Name}"], table.Rows);
            Assert.Equal(64, table.Sha256.Length);
        }

        Assert.DoesNotContain(opened.Manifest.Tables, table => table.Name == "backups" || table.Name == "__ef_migrations_history");
        Assert.Contains(opened.Manifest.Assets, entry => entry.Id == asset.Id && entry.Sha256 == asset.Sha256);
        Assert.Equal(backup["core_version"]!.GetValue<string>(), opened.Manifest.CoreVersion);
        Assert.True(opened.Manifest.SchemaVersion.ContainsKey("sales") && opened.Manifest.SchemaVersion.ContainsKey("platform"));
        var order = opened.Manifest.Tables.Select(table => $"{table.Schema}.{table.Name}").ToList();
        Assert.True(order.IndexOf("identity.roles") < order.IndexOf("identity.role_permissions"), "parents must come before their children");
    }

    private async Task<bool> MaintenanceAsync() =>
        await ScalarAsync<string>("SELECT value FROM platform.system_state WHERE key = 'maintenance_mode'") == "true";
}
