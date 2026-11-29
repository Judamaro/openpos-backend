// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>SEG-02: manual backups, their file, verification, listing, download, settings, exclusion, failure, retention, the daily job and the dashboard alert.</summary>
[Collection(ApiCollection.Name)]
public sealed class BackupTests(OpenPosFixture fixture) : PlatformTestBase(fixture)
{
    [Fact]
    public async Task CreateBackup_AsAdmin_WritesAnEncryptedVerifiedFileAndRecordsIt()
    {
        var (_, admin, _) = await SeedBusinessAsync();

        var backup = await TakeBackupAsync(admin);
        var bytes = await File.ReadAllBytesAsync(FileOf(backup));

        Assert.Equal("COMPLETED", backup["status"]!.GetValue<string>());
        Assert.Equal("MANUAL", backup["kind"]!.GetValue<string>());
        Assert.Equal(bytes.Length, backup["size_bytes"]!.GetValue<long>());
        Assert.Equal(Sha256Hex(bytes), backup["checksum"]!.GetValue<string>());
        Assert.NotNull(backup["verified_at"]);
        Assert.NotNull(backup["core_version"]);
        Assert.True(backup["schema_version"]!["platform"]!.AsArray().Count >= 3);
        Assert.Equal("OPBK", Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.DoesNotContain("Tienda de Prueba", Encoding.UTF8.GetString(bytes));
        Assert.Equal(1, await OutboxCountAsync("backup.completed"));
        Assert.Equal(1, await AuditCountAsync("system.backup.completed"));
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM platform.backups WHERE checksum IS NULL AND status = 'COMPLETED'"));
    }

    [Fact]
    public async Task CreateBackup_Twice_ListsBothNewestFirstWithCursorPagination()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var first = await TakeBackupAsync(admin);
        var second = await TakeBackupAsync(admin);

        var page = await OkAsync(await GetAsync(admin, "/api/v1/backups?limit=1"));
        var next = await OkAsync(await GetAsync(admin, $"/api/v1/backups?limit=1&cursor={page["next_cursor"]!.GetValue<string>()}"));

        Assert.Equal(second["id"]!.GetValue<Guid>(), page["data"]![0]!["id"]!.GetValue<Guid>());
        Assert.Equal(first["id"]!.GetValue<Guid>(), next["data"]![0]!["id"]!.GetValue<Guid>());
        Assert.Null(next["next_cursor"]);
    }

    [Fact]
    public async Task Download_OfACompletedBackup_ReturnsTheSameBytesAndIsAudited()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var backup = await TakeBackupAsync(admin);

        var response = await GetAsync(admin, $"/api/v1/backups/{backup["id"]!.GetValue<Guid>()}/download");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(await File.ReadAllBytesAsync(FileOf(backup)), await response.Content.ReadAsByteArrayAsync());
        Assert.Equal(1, await AuditCountAsync("system.backup.downloaded"));
        Assert.Equal((HttpStatusCode.NotFound, "NOT_FOUND"), await FailureAsync(await GetAsync(admin, $"/api/v1/backups/{Guid.NewGuid()}/download")));
    }

    [Fact]
    public async Task Backups_WithoutTheSensitivePermission_AreForbiddenAndTheAttemptIsAudited()
    {
        await CompleteSetupAsync();
        var cashier = await CreateCashierClientAsync();

        Assert.Equal(HttpStatusCode.Forbidden, (await PostBackupAsync(cashier.Client)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(cashier.Client, "/api/v1/backups")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(cashier.Client, $"/api/v1/backups/{Guid.NewGuid()}/restore", new { password = "x", confirmation = "RESTAURAR" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PutLatestAsync(cashier.Client, "/api/v1/settings/backups", new { schedule_hour = 4 })).StatusCode);
        Assert.True(await AuditCountAsync("security.permission_denied") >= 4);
    }

    [Fact]
    public async Task CreateBackup_WhileAnotherBackupOrRestoreRuns_ReturnsBackupInProgress()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        await using var held = await BackupLock.TryAcquireAsync(Services.GetRequiredService<NpgsqlDataSource>(), CancellationToken.None);
        Assert.NotNull(held);

        var response = await PostBackupAsync(admin);

        Assert.Equal((HttpStatusCode.Conflict, "BACKUP_IN_PROGRESS"), await FailureAsync(response));
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM platform.backups"));
    }

    [Fact]
    public async Task CreateBackup_WithTwoSimultaneousRequests_RunsOneAndRejectsTheOther()
    {
        await SeedBusinessAsync();
        var admin = await CreateAdminClientAsync();

        var responses = await Task.WhenAll(PostBackupAsync(admin), PostBackupAsync(admin), PostBackupAsync(admin));

        var statuses = responses.Select(response => response.StatusCode).ToList();
        Assert.Contains(HttpStatusCode.Created, statuses);
        Assert.All(statuses, status => Assert.True(status is HttpStatusCode.Created or HttpStatusCode.Conflict));
        Assert.Equal(statuses.Count(status => status == HttpStatusCode.Created), await ScalarAsync<long>("SELECT count(*) FROM platform.backups WHERE status = 'COMPLETED'"));
    }

    [Fact]
    public async Task CreateBackup_WithoutAnEncryptionKey_RefusesToRun()
    {
        await CompleteSetupAsync();
        using var factory = Fixture.Factory.WithWebHostBuilder(builder => builder.UseSetting("Backups:EncryptionKey", string.Empty));
        var admin = await LoginAsync("admin", TestPassword);
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = admin.DefaultRequestHeaders.Authorization;

        var response = await client.PostAsync("/api/v1/backups", null);

        Assert.Equal((HttpStatusCode.Conflict, "BACKUP_NOT_CONFIGURED"), await FailureAsync(response));
    }

    [Fact]
    public async Task CreateBackup_WhenTheDestinationCannotBeWritten_RecordsTheFailureAndPublishesBackupFailed()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await PutLatestAsync(admin, "/api/v1/settings/backups", new { destination_path = "/proc/openpos/forbidden" })).StatusCode);

        var response = await PostBackupAsync(admin);

        Assert.Equal((HttpStatusCode.InternalServerError, "INTERNAL_ERROR"), await FailureAsync(response));
        Assert.Equal("FAILED", await ScalarAsync<string>("SELECT status FROM platform.backups"));
        Assert.NotNull(await ScalarAsync<string>("SELECT error FROM platform.backups"));
        Assert.Equal(1, await OutboxCountAsync("backup.failed"));
        Assert.Equal(1, await AuditCountAsync("system.backup.failed"));
    }

    [Fact]
    public async Task Settings_DefaultToThreeInTheMorningAnd7Daily4Weekly12Monthly_AndAcceptChanges()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();

        var defaults = await OkAsync(await GetAsync(admin, "/api/v1/settings/backups"));
        var updated = await OkAsync(await PutLatestAsync(admin, "/api/v1/settings/backups", new { schedule_hour = 5, retention_daily = 3, retention_weekly = 2, retention_monthly = 6, destination_path = "/data/other", test_restore_enabled = true }));
        var kept = await OkAsync(await PutLatestAsync(admin, "/api/v1/settings/backups", new { schedule_hour = 6 }));

        Assert.Equal((3, 7, 4, 12), (defaults["schedule_hour"]!.GetValue<int>(), defaults["retention_daily"]!.GetValue<int>(), defaults["retention_weekly"]!.GetValue<int>(), defaults["retention_monthly"]!.GetValue<int>()));
        Assert.Null(defaults["destination_path"]);
        Assert.False(defaults["test_restore_enabled"]!.GetValue<bool>());
        Assert.Equal((5, 3, 2, 6, "/data/other", true), (updated["schedule_hour"]!.GetValue<int>(), updated["retention_daily"]!.GetValue<int>(), updated["retention_weekly"]!.GetValue<int>(), updated["retention_monthly"]!.GetValue<int>(), updated["destination_path"]!.GetValue<string>(), updated["test_restore_enabled"]!.GetValue<bool>()));
        Assert.Equal((6, 3, "/data/other"), (kept["schedule_hour"]!.GetValue<int>(), kept["retention_daily"]!.GetValue<int>(), kept["destination_path"]!.GetValue<string>()));
        Assert.Equal(2, await AuditCountAsync("system.backup_settings.updated"));
    }

    [Theory]
    [InlineData("{\"schedule_hour\":24}")]
    [InlineData("{\"schedule_hour\":-1}")]
    [InlineData("{\"retention_daily\":0}")]
    [InlineData("{\"retention_weekly\":-3}")]
    public async Task Settings_WithInvalidValues_AreRejected(string body)
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();

        var version = ETagOf(await GetAsync(admin, "/api/v1/settings/backups"));
        using var request = new HttpRequestMessage(HttpMethod.Put, "/api/v1/settings/backups") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        request.Headers.TryAddWithoutValidation("If-Match", version);
        var response = await admin.SendAsync(request);

        Assert.Equal((HttpStatusCode.BadRequest, "VALIDATION_FAILED"), await FailureAsync(response));
    }

    [Fact]
    public async Task Retention_AfterANewScheduledBackup_PrunesTheOldOnesAndDeletesTheirFiles()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await PutLatestAsync(admin, "/api/v1/settings/backups", new { retention_daily = 2, retention_weekly = 0, retention_monthly = 0 })).StatusCode);
        var taken = new List<Backup>();
        for (var day = 0; day < 4; day++)
        {
            var result = await TakeScheduledBackupAsync();
            Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Detail : null);
            taken.Add(result.Value);
            Clock.Advance(TimeSpan.FromDays(1));
        }

        var listed = await OkAsync(await GetAsync(admin, "/api/v1/backups"));

        Assert.Equal([false, false, true, true], taken.Select(backup => File.Exists(Path.Combine(BackupsPath, backup.FileName!))).ToArray());
        Assert.Equal(2, listed["data"]!.AsArray().Count);
        Assert.Equal(2, await ScalarAsync<long>("SELECT count(*) FROM platform.backups WHERE status = 'PRUNED'"));
        Assert.Equal(2, await ScalarAsync<long>("SELECT count(*) FROM platform.backups WHERE status = 'COMPLETED'"));
        Assert.True(await AuditCountAsync("system.backup.pruned") >= 1);
    }

    [Fact]
    public async Task Retention_OfManualBackups_KeepsThemForThirtyDaysEvenWhenAScheduledOneFollowsTheSameDay()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var manual = await TakeBackupAsync(admin);
        Assert.True((await TakeScheduledBackupAsync()).IsSuccess);

        Assert.True(File.Exists(FileOf(manual)));
        Clock.Advance(TimeSpan.FromDays(31));
        Assert.True((await TakeScheduledBackupAsync()).IsSuccess);

        Assert.False(File.Exists(FileOf(manual)));
        Assert.Equal("PRUNED", await ScalarAsync<string>("SELECT status FROM platform.backups WHERE id = @id", ("id", manual["id"]!.GetValue<Guid>())));
    }

    [Fact]
    public async Task ScheduledJob_RunsOncePerDayAfterTheConfiguredHourAndCatchesUpLater()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await PutLatestAsync(admin, "/api/v1/settings/backups", new { schedule_hour = 0 })).StatusCode);

        await RunJobAsync();
        await RunJobAsync();
        var firstDay = await ScalarAsync<long>("SELECT count(*) FROM platform.backups WHERE kind = 'SCHEDULED' AND status = 'COMPLETED'");
        Clock.Advance(TimeSpan.FromHours(25));
        await RunJobAsync();

        Assert.Equal(1, firstDay);
        Assert.Equal(2, await ScalarAsync<long>("SELECT count(*) FROM platform.backups WHERE kind = 'SCHEDULED' AND status = 'COMPLETED'"));
        Assert.Equal(2, await OutboxCountAsync("backup.completed"));
    }

    [Fact]
    public async Task ScheduledJob_BeforeTheConfiguredHour_DoesNothing()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        var settings = await WithScopeAsync(sp => sp.GetRequiredService<IBusinessSettingsReader>().GetAsync());
        var localHour = TimeZoneInfo.ConvertTime(Clock.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(settings!.Timezone)).Hour;
        Assert.Equal(HttpStatusCode.OK, (await PutLatestAsync(admin, "/api/v1/settings/backups", new { schedule_hour = (localHour + 1) % 24 })).StatusCode);

        await RunJobAsync();

        // An hour that is later today does nothing; (localHour + 1) % 24 == 0 at 23:xx means "tomorrow", which is not yet due either.
        Assert.Equal(localHour == 23 ? 1 : 0, await ScalarAsync<long>("SELECT count(*) FROM platform.backups"));
    }

    [Fact]
    public async Task ScheduledJob_WhenItFails_RetriesAtMostThreeTimesADayAndPublishesBackupFailed()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        Assert.Equal(HttpStatusCode.OK, (await PutLatestAsync(admin, "/api/v1/settings/backups", new { schedule_hour = 0, destination_path = "/proc/openpos/forbidden" })).StatusCode);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            await RunJobAsync();
        }

        Assert.Equal(3, await ScalarAsync<long>("SELECT count(*) FROM platform.backups WHERE status = 'FAILED'"));
        Assert.Equal(3, await OutboxCountAsync("backup.failed"));
    }

    [Fact]
    public async Task Dashboard_WithoutBackupsOrWithOneOlderThan48Hours_RaisesBackupOverdue()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();

        var never = await OkAsync(await GetAsync(admin, "/api/v1/dashboard"));
        await TakeBackupAsync(admin);
        Clock.Advance(TimeSpan.FromSeconds(61));
        var fresh = await OkAsync(await GetAsync(admin, "/api/v1/dashboard"));
        Clock.Advance(TimeSpan.FromHours(47));
        var almost = await OkAsync(await GetAsync(admin, "/api/v1/dashboard"));
        Clock.Advance(TimeSpan.FromHours(2));
        var overdue = await OkAsync(await GetAsync(admin, "/api/v1/dashboard"));

        Assert.True(never["backup_overdue"]!.GetValue<bool>());
        Assert.Null(never["last_backup_at"]);
        Assert.False(fresh["backup_overdue"]!.GetValue<bool>());
        Assert.NotNull(fresh["last_backup_at"]);
        Assert.False(almost["backup_overdue"]!.GetValue<bool>());
        Assert.True(overdue["backup_overdue"]!.GetValue<bool>());
    }

    [Fact]
    public async Task Dashboard_ComputedWithTheMargin_IsAuditedBecauseTheMarginIsSensitive()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();

        Assert.Equal(HttpStatusCode.OK, (await GetAsync(admin, "/api/v1/dashboard")).StatusCode);

        Assert.Equal(1, await AuditCountAsync("reports.margin.read"));
    }

    private Task RunJobAsync() =>
        WithScopeAsync(sp => sp.GetServices<IScheduledJob>().Single(job => job.Name == "platform.scheduled-backup").ExecuteAsync(CancellationToken.None));
}
