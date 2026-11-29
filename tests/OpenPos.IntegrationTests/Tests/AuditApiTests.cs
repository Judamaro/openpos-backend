// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>SEG-01: audit query, chain verification, export, immutability for the application role and archives after the retention window.</summary>
[Collection(ApiCollection.Name)]
public sealed class AuditApiTests(OpenPosFixture fixture) : PlatformTestBase(fixture)
{
    [Fact]
    public async Task List_FiltersByActionActorAndEntityAndPagesWithACursor()
    {
        var setup = await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        await TakeBackupAsync(admin);
        await TakeBackupAsync(admin);

        var byAction = await OkAsync(await GetAsync(admin, "/api/v1/audit?action=system.backup.completed"));
        var byEntity = await OkAsync(await GetAsync(admin, $"/api/v1/audit?entity_type=backup&entity_id={byAction["data"]![0]!["entity_id"]!.GetValue<string>()}"));
        var all = await OkAsync(await GetAsync(admin, "/api/v1/audit?limit=2"));
        var next = await OkAsync(await GetAsync(admin, $"/api/v1/audit?limit=2&cursor={all["next_cursor"]!.GetValue<string>()}"));
        var future = await OkAsync(await GetAsync(admin, $"/api/v1/audit?from={Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(1).ToString("O"))}"));

        Assert.Equal(2, byAction["data"]!.AsArray().Count);
        Assert.Single(byEntity["data"]!.AsArray());
        Assert.Equal(2, all["data"]!.AsArray().Count);
        Assert.True(all["data"]![0]!["seq"]!.GetValue<long>() > all["data"]![1]!["seq"]!.GetValue<long>());
        Assert.True(all["data"]![1]!["seq"]!.GetValue<long>() > next["data"]![0]!["seq"]!.GetValue<long>());
        Assert.Empty(future["data"]!.AsArray());
        Assert.Equal(setup.AdminUserId, (await OkAsync(await GetAsync(admin, $"/api/v1/audit?actor_id={setup.AdminUserId}&limit=1")))["data"]![0]!["actor_id"]!.GetValue<Guid>());
        Assert.Equal(HttpStatusCode.BadRequest, (await GetAsync(admin, "/api/v1/audit?cursor=garbage")).StatusCode);
    }

    [Fact]
    public async Task Audit_WithoutThePermissions_IsForbidden()
    {
        await CompleteSetupAsync();
        var reader = CreateAuthenticatedClient("audit.read");

        Assert.Equal(HttpStatusCode.OK, (await GetAsync(reader, "/api/v1/audit")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(reader, "/api/v1/audit/export?format=csv")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(CreateAuthenticatedClient("catalog.read"), "/api/v1/audit")).StatusCode);
    }

    [Fact]
    public async Task Verify_OfAnIntactChain_IsValidAndOfATamperedOne_Is200WithTheFirstBrokenEntry()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        await TakeBackupAsync(admin);

        var intact = await OkAsync(await GetAsync(admin, "/api/v1/audit/verify"));
        var target = await ScalarAsync<Guid>("SELECT id FROM platform.audit_log WHERE action = 'system.backup.completed'");
        await ExecuteSqlAsync("UPDATE platform.audit_log SET after = '{\"tampered\":true}' WHERE id = @id", ("id", target));
        var broken = await OkAsync(await GetAsync(admin, "/api/v1/audit/verify"));

        Assert.True(intact["valid"]!.GetValue<bool>());
        Assert.True(intact["checked"]!.GetValue<long>() > 0);
        Assert.Null(intact["first_broken_id"]);
        Assert.False(broken["valid"]!.GetValue<bool>());
        Assert.Equal(target, broken["first_broken_id"]!.GetValue<Guid>());
    }

    [Fact]
    public async Task Export_AsCsv_IsAuditedAndAbove_TheSynchronousLimitBecomesADownloadableJob()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();
        await TakeBackupAsync(admin);

        var response = await GetAsync(admin, "/api/v1/audit/export?format=csv&action=system.backup.completed");
        var csv = Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync());

        Assert.Equal("text/csv", response.Content.Headers.ContentType!.MediaType);
        Assert.Contains("system.backup.completed", csv);
        Assert.StartsWith("﻿id,seq,created_at", csv);
        Assert.Equal(1, await AuditCountAsync("report.exported"));

        var options = Services.GetRequiredService<IOptions<ReportingOptions>>().Value;
        options.SyncExportMaxRows = 0;
        try
        {
            var accepted = await OkAsync(await GetAsync(admin, "/api/v1/audit/export?format=csv"), HttpStatusCode.Accepted);
            await WithScopeAsync(sp => sp.GetRequiredService<ExportJobProcessor>().ProcessPendingAsync());
            var file = await GetAsync(admin, $"/api/v1/exports/{accepted["job_id"]!.GetValue<Guid>()}/download");

            Assert.Equal(HttpStatusCode.OK, file.StatusCode);
            Assert.Contains("system.backup.completed", Encoding.UTF8.GetString(await file.Content.ReadAsByteArrayAsync()));
        }
        finally
        {
            options.SyncExportMaxRows = 10_000;
        }
    }

    [Fact]
    public async Task ApplicationRole_CanInsertAndReadAuditEntriesButNeverUpdateDeleteOrTruncateThem()
    {
        await CompleteSetupAsync();
        await using var connection = new NpgsqlConnection(Fixture.ConnectionString);
        await connection.OpenAsync();
        await Run(connection, "SET ROLE openpos_app");

        Assert.True((long)(await Scalar(connection, "SELECT count(*) FROM platform.audit_log"))! >= 0);
        await Run(connection, "INSERT INTO platform.audit_log (id, created_at, action, prev_hash, hash) VALUES (gen_random_uuid(), now(), 'test.insert', 'p', 'h')");
        foreach (var statement in new[]
        {
            "UPDATE platform.audit_log SET action = 'forged'",
            "DELETE FROM platform.audit_log",
            "TRUNCATE platform.audit_log",
        })
        {
            var exception = await Assert.ThrowsAsync<PostgresException>(() => Run(connection, statement));
            Assert.Equal("42501", exception.SqlState);
        }
    }

    [Fact]
    public async Task Archive_OfAMonthOlderThanTheRetention_IsCompressedSignedStoredAndTheRowsStay()
    {
        await CompleteSetupAsync();
        await ExecuteSqlAsync("CREATE TABLE IF NOT EXISTS platform.audit_log_2018_03 PARTITION OF platform.audit_log FOR VALUES FROM ('2018-03-01') TO ('2018-04-01')");
        await ExecuteSqlAsync("INSERT INTO platform.audit_log (id, created_at, action, prev_hash, hash) SELECT gen_random_uuid(), '2018-03-10', 'old.action', 'p', 'h' FROM generate_series(1, 3)");
        var admin = await CreateAdminClientAsync();

        var created = await WithScopeAsync(sp => sp.GetRequiredService<AuditArchiver>().ArchiveExpiredAsync(CancellationToken.None));
        var again = await WithScopeAsync(sp => sp.GetRequiredService<AuditArchiver>().ArchiveExpiredAsync(CancellationToken.None));
        var list = await OkAsync(await GetAsync(admin, "/api/v1/audit/archives"));
        var archive = list.AsArray().Single()!;
        var download = await GetAsync(admin, $"/api/v1/audit/archives/{archive["id"]!.GetValue<Guid>()}/download");
        var bytes = await download.Content.ReadAsByteArrayAsync();

        Assert.Equal(1, created);
        Assert.Equal(0, again);
        Assert.Equal("audit_log_2018_03", archive["partition"]!.GetValue<string>());
        Assert.Equal(3, archive["row_count"]!.GetValue<long>());
        Assert.True(AuditArchiveSignature.Verify(Encoding.UTF8.GetBytes(OpenPosApiFactory.AuditSigningKey), bytes, archive["signature"]!.GetValue<string>()));
        Assert.Equal(archive["sha256"]!.GetValue<string>(), Sha256Hex(bytes));
        await using var gzip = new System.IO.Compression.GZipStream(new MemoryStream(bytes), System.IO.Compression.CompressionMode.Decompress);
        Assert.Equal(3, (await new StreamReader(gzip).ReadToEndAsync()).Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Equal(3, await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'old.action'"));
        Assert.Equal(1, await AuditCountAsync("audit.archive.created"));
    }

    private static async Task Run(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task<object?> Scalar(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync();
    }
}
