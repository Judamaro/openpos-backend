// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

public sealed class AuditTests(OpenPosFixture fixture) : ApiTestBase(fixture)
{
    private Task RecordAsync(AuditEntry entry) =>
        WithScopeAsync(async sp =>
        {
            await using var tx = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            await sp.GetRequiredService<IAuditLog>().RecordAsync(entry);
            await tx.CommitAsync();
        });

    private Task<AuditChainVerification> VerifyAsync(DateTimeOffset? from = null, DateTimeOffset? to = null) =>
        Services.GetRequiredService<IAuditChainVerifier>().VerifyAsync(from, to);

    [Fact]
    public async Task An_empty_log_verifies_as_valid()
    {
        var result = await VerifyAsync();
        Assert.True(result.Valid);
        Assert.Equal(0, result.EntriesChecked);
    }

    [Fact]
    public async Task Entries_are_chained_and_the_verifier_accepts_the_chain()
    {
        for (var i = 0; i < 5; i++)
        {
            await RecordAsync(new AuditEntry("probe.item.updated", "item", i.ToString(), Before: new { value = i }, After: new { value = i + 1 }));
        }

        var result = await VerifyAsync();

        Assert.True(result.Valid);
        Assert.Equal(5, result.EntriesChecked);
        Assert.Equal(string.Empty, (await ScalarAsync<string>("SELECT prev_hash FROM platform.audit_log ORDER BY seq LIMIT 1")));
        Assert.Equal(4, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log a JOIN platform.audit_log b ON b.prev_hash = a.hash")));
        Assert.Equal(64, (await ScalarAsync<int>("SELECT length(hash) FROM platform.audit_log LIMIT 1")));
    }

    [Fact]
    public async Task The_verifier_reports_the_first_tampered_entry()
    {
        for (var i = 0; i < 4; i++)
        {
            await RecordAsync(new AuditEntry("probe.item.updated", "item", i.ToString(), After: new { value = i }));
        }

        var victim = await ScalarAsync<Guid>("SELECT id FROM platform.audit_log ORDER BY seq OFFSET 1 LIMIT 1");
        await ExecuteSqlAsync("UPDATE platform.audit_log SET action = 'probe.item.deleted' WHERE id = @id", ("id", victim));

        var result = await VerifyAsync();

        Assert.False(result.Valid);
        Assert.Equal(victim, result.FirstBrokenId);
        Assert.Equal(2, result.EntriesChecked);
    }

    [Fact]
    public async Task The_verifier_detects_changed_payloads_and_deleted_entries()
    {
        for (var i = 0; i < 4; i++)
        {
            await RecordAsync(new AuditEntry("probe.item.updated", "item", i.ToString(), After: new { value = i }));
        }

        var ids = await WithScopeAsync(async sp =>
        {
            await using var connection = new NpgsqlConnection(Fixture.ConnectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand("SELECT id FROM platform.audit_log ORDER BY seq", connection);
            var list = new List<Guid>();
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                list.Add(reader.GetGuid(0));
            }

            return list;
        });

        await ExecuteSqlAsync("UPDATE platform.audit_log SET after = '{\"value\": 999}'::json WHERE id = @id", ("id", ids[2]));
        Assert.Equal(ids[2], (await VerifyAsync()).FirstBrokenId);

        // Deleting an entry breaks the link of its successor.
        await ExecuteSqlAsync("UPDATE platform.audit_log SET after = '{\"value\":2}'::json WHERE id = @id", ("id", ids[2]));
        Assert.True((await VerifyAsync()).Valid);
        await ExecuteSqlAsync("DELETE FROM platform.audit_log WHERE id = @id", ("id", ids[1]));
        Assert.Equal(ids[2], (await VerifyAsync()).FirstBrokenId);
    }

    [Fact]
    public async Task Concurrent_writers_still_produce_a_valid_chain()
    {
        await Task.WhenAll(Enumerable.Range(0, 25).Select(index => RecordAsync(new AuditEntry("probe.concurrent", "item", index.ToString()))));

        var result = await VerifyAsync();

        Assert.True(result.Valid);
        Assert.Equal(25, result.EntriesChecked);
    }

    [Fact]
    public async Task Verification_can_be_restricted_to_a_date_range()
    {
        for (var i = 0; i < 3; i++)
        {
            await RecordAsync(new AuditEntry("probe.item.updated", "item", i.ToString()));
        }

        var middle = await ScalarAsync<DateTime>("SELECT created_at FROM platform.audit_log ORDER BY seq OFFSET 1 LIMIT 1");
        var result = await VerifyAsync(from: new DateTimeOffset(DateTime.SpecifyKind(middle, DateTimeKind.Utc)));

        Assert.True(result.Valid);
        Assert.Equal(2, result.EntriesChecked);
    }

    [Fact]
    public async Task Card_numbers_are_redacted_before_they_reach_the_audit_trail()
    {
        await RecordAsync(new AuditEntry(
            "probe.payment.captured",
            "payment",
            "4111111111111111",
            Before: new { note = "paid with 4111 1111 1111 1111", amount = 5555555555554444L },
            After: new { reference = "ok-482913" }));

        var stored = (await ScalarAsync<string>("SELECT concat_ws(' ', entity_id, before::text, after::text) FROM platform.audit_log"))!;

        Assert.DoesNotContain("4111", stored);
        Assert.DoesNotContain("5555555555554444", stored);
        Assert.Contains("[PAN ****1111]", stored);
        Assert.Contains("ok-482913", stored);
        Assert.True((await VerifyAsync()).Valid);
    }

    [Fact]
    public async Task An_audit_entry_is_rolled_back_with_its_transaction()
    {
        await WithScopeAsync(async sp =>
        {
            await using var tx = await sp.GetRequiredService<IUnitOfWork>().BeginAsync();
            await sp.GetRequiredService<IAuditLog>().RecordAsync(new AuditEntry("probe.rolled.back"));
            await tx.RollbackAsync();
        });

        Assert.Equal(0, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log")));
    }

    [Fact]
    public async Task Recording_without_an_open_transaction_uses_its_own()
    {
        await WithScopeAsync(sp => sp.GetRequiredService<IAuditLog>().RecordAsync(new AuditEntry("probe.standalone")));
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log")));
    }

    [Fact]
    public async Task The_application_role_can_insert_and_select_but_not_update_or_delete()
    {
        await RecordAsync(new AuditEntry("probe.item.updated", "item", "1"));

        await using var connection = new NpgsqlConnection(Fixture.ConnectionString);
        await connection.OpenAsync();
        await Exec(connection, "SET ROLE openpos_app");

        Assert.Equal(1, (await Scalar(connection, "SELECT count(*) FROM platform.audit_log")));

        var update = await Assert.ThrowsAsync<PostgresException>(() => Exec(connection, "UPDATE platform.audit_log SET action = 'x'"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, update.SqlState);
        var delete = await Assert.ThrowsAsync<PostgresException>(() => Exec(connection, "DELETE FROM platform.audit_log"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, delete.SqlState);
        var truncate = await Assert.ThrowsAsync<PostgresException>(() => Exec(connection, "TRUNCATE platform.audit_log"));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, truncate.SqlState);

        await Exec(connection, "INSERT INTO platform.audit_log (id, created_at, action, prev_hash, hash) VALUES (gen_random_uuid(), now(), 'x', '', 'h')");
        await Exec(connection, "INSERT INTO platform.outbox (id, type, occurred_at, payload) VALUES (gen_random_uuid(), 't', now(), '{}')");

        static async Task Exec(NpgsqlConnection c, string sql)
        {
            await using var command = new NpgsqlCommand(sql, c);
            await command.ExecuteNonQueryAsync();
        }

        static async Task<long> Scalar(NpgsqlConnection c, string sql)
        {
            await using var command = new NpgsqlCommand(sql, c);
            return (long)(await command.ExecuteScalarAsync())!;
        }
    }

    [Fact]
    public async Task The_table_is_partitioned_by_month_with_a_default_partition_and_the_documented_indexes()
    {
        Assert.Equal("r", (await ScalarAsync<string>("SELECT partstrat::text FROM pg_partitioned_table WHERE partrelid = 'platform.audit_log'::regclass")));
        Assert.True(((await ScalarAsync<long>("SELECT count(*) FROM pg_inherits WHERE inhparent = 'platform.audit_log'::regclass"))) >= 14); // default + current + 12 ahead
        Assert.Equal(1, (await ScalarAsync<long>("SELECT count(*) FROM pg_class WHERE relname = 'audit_log_default'")));

        var indexes = (await ScalarAsync<string>("SELECT string_agg(indexdef, ' | ') FROM pg_indexes WHERE schemaname = 'platform' AND tablename = 'audit_log'"))!;
        Assert.Contains("(created_at)", indexes);
        Assert.Contains("(actor_id, created_at)", indexes);
        Assert.Contains("(entity_type, entity_id)", indexes);

        // The maintenance function is idempotent.
        Assert.Equal(0, (await ScalarAsync<int>("SELECT platform.ensure_audit_partitions(12)")));
        Assert.True(((await ScalarAsync<int>("SELECT platform.ensure_audit_partitions(14)"))) > 0);
    }
}
