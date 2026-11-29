// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>
/// SEG-01 RN-3: the API runs as the restricted login role <c>openpos_app</c> (the compose default), which cannot rewrite the audit trail
/// or the append-only ledgers. The whole suite already runs the host with that role; these tests pin the grants.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class LeastPrivilegeRoleTests(OpenPosFixture fixture) : ApiTestBase(fixture)
{
    private static readonly string[] AppendOnlyTables =
    [
        "platform.audit_log",
        "inventory.stock_movements",
        "cash.cash_movements",
        "cash.cash_session_entries",
        "sales.payments",
    ];

    private async Task<NpgsqlConnection> OpenAsAppAsync()
    {
        var connection = new NpgsqlConnection(Fixture.AppConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    private static async Task<string?> SqlStateOfAsync(NpgsqlConnection connection, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        try
        {
            await command.ExecuteNonQueryAsync();
            return null;
        }
        catch (PostgresException exception)
        {
            return exception.SqlState;
        }
    }

    [Fact]
    public async Task TheApiHost_RunsAsTheRestrictedLoginRoleAndServesNormalRequests()
    {
        await CompleteSetupAsync();
        var admin = await CreateAdminClientAsync();

        var user = await WithScopeAsync(sp => sp.GetRequiredService<IDbSession>().ExecuteScalarAsync<string>("SELECT current_user"));
        var created = await admin.PostAsJsonAsync("/api/v1/categories", new { name = "Bebidas" }, Json);

        Assert.Equal("openpos_app", user);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.True(await ScalarAsync<long>("SELECT count(*) FROM platform.audit_log WHERE action = 'catalog.category.created'") > 0);
    }

    [Fact]
    public async Task TheAppRole_IsALoginRoleWithoutAdministrativePrivilegesThatOwnsNothing()
    {
        Assert.True(await ScalarAsync<bool>("SELECT rolcanlogin FROM pg_roles WHERE rolname = 'openpos_app'"));
        Assert.False(await ScalarAsync<bool>("SELECT rolsuper OR rolcreatedb OR rolcreaterole OR rolbypassrls FROM pg_roles WHERE rolname = 'openpos_app'"));
        Assert.Equal(0, await ScalarAsync<long>("SELECT count(*) FROM pg_class c JOIN pg_roles r ON r.oid = c.relowner WHERE r.rolname = 'openpos_app'"));
        Assert.False(await ScalarAsync<bool>("SELECT has_schema_privilege('openpos_app', 'platform', 'CREATE')"));
    }

    [Theory]
    [InlineData("platform.audit_log")]
    [InlineData("inventory.stock_movements")]
    [InlineData("cash.cash_movements")]
    [InlineData("cash.cash_session_entries")]
    [InlineData("sales.payments")]
    public async Task TheAppRole_OnAnAppendOnlyTable_CanOnlyInsertAndSelect(string table)
    {
        var granted = await ScalarAsync<string>(
            "SELECT string_agg(privilege, ',' ORDER BY privilege) FROM unnest(ARRAY['SELECT','INSERT','UPDATE','DELETE','TRUNCATE']) AS privilege WHERE has_table_privilege('openpos_app', @table, privilege)",
            ("table", table));

        Assert.Equal("INSERT,SELECT", granted);
    }

    [Fact]
    public async Task TamperingWithTheAuditTrailOrTheLedgersAsTheAppRole_IsDenied()
    {
        await CompleteSetupAsync();
        await using var connection = await OpenAsAppAsync();

        Assert.Equal("openpos_app", await new NpgsqlCommand("SELECT current_user", connection).ExecuteScalarAsync());
        Assert.Null(await SqlStateOfAsync(connection, "INSERT INTO platform.audit_log (id, created_at, action, prev_hash, hash) VALUES (gen_random_uuid(), now(), 'test.insert', 'p', 'h')"));
        foreach (var table in AppendOnlyTables)
        {
            Assert.Equal("42501", await SqlStateOfAsync(connection, $"UPDATE {table} SET id = id"));
            Assert.Equal("42501", await SqlStateOfAsync(connection, $"DELETE FROM {table}"));
            Assert.Equal("42501", await SqlStateOfAsync(connection, $"TRUNCATE {table}"));
        }

        // It cannot change the structure or drop what it may not touch either.
        Assert.Equal("42501", await SqlStateOfAsync(connection, "DROP TABLE platform.audit_log"));
        Assert.Equal("42501", await SqlStateOfAsync(connection, "ALTER TABLE platform.audit_log DISABLE TRIGGER ALL"));
        Assert.Equal("42501", await SqlStateOfAsync(connection, "CREATE TABLE platform.evil (id int)"));
    }

    [Fact]
    public async Task TheAppRole_ReadsTheAuditPartitionsButCannotWriteThemDirectly()
    {
        await CompleteSetupAsync();
        await using var connection = await OpenAsAppAsync();
        var partition = await ScalarAsync<string>("SELECT c.relname FROM pg_inherits i JOIN pg_class c ON c.oid = i.inhrelid WHERE i.inhparent = 'platform.audit_log'::regclass ORDER BY c.relname LIMIT 1");

        Assert.Null(await SqlStateOfAsync(connection, $"SELECT count(*) FROM platform.\"{partition}\""));
        Assert.Equal("42501", await SqlStateOfAsync(connection, $"DELETE FROM platform.\"{partition}\""));
        Assert.Equal("42501", await SqlStateOfAsync(connection, $"UPDATE platform.\"{partition}\" SET action = 'forged'"));
    }
}
