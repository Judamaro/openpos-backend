// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.IntegrationTests.Tests;

/// <summary>
/// TDD 0.2: every table of the module schemas carries <c>created_at</c>, <c>updated_at</c>, <c>created_by</c> and <c>version</c>, except the
/// reviewed exemptions below (ledgers, projections, counters and infrastructure tables). A new table without the columns fails here; an exemption
/// whose table or column disappeared fails too, so the list cannot rot.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class SchemaConventionTests(OpenPosFixture fixture) : ApiTestBase(fixture)
{
    private static readonly string[] Schemas = ["cash", "catalog", "customers", "identity", "integrations", "inventory", "organization", "platform", "purchasing", "reporting", "sales", "sync"];

    private static readonly string[] StandardColumns = ["created_at", "updated_at", "created_by", "version"];

    private const string Ledger = "insert-only ledger (rows are never updated, so no updated_at or version)";

    private const string Projection = "projection rebuilt from events (facts and counters, no user edits)";

    private const string CounterRow = "counter or sequence row incremented atomically in SQL";

    private const string Infrastructure = "infrastructure row owned by a background mechanism, not business data";

    private const string EfHistory = "EF Core migrations history table, owned by the framework";

    /// <summary>Reviewed exemptions: table, exempted columns (empty means the table is fully exempt) and the reason.</summary>
    private static readonly (string Table, string[] Columns, string Reason)[] Exemptions =
    [
        ("cash.cash_movements", ["version"], Ledger),
        ("cash.cash_session_entries", ["version"], Ledger),
        ("cash.cash_session_method_totals", [], "closing totals of a session, written once when the session closes"),
        ("cash.cash_session_counters", [], CounterRow),
        ("catalog.price_history", [], Ledger),
        ("catalog.import_job_rows", [], "validation rows of an import job, bulk-written with COPY and deleted with the job"),
        ("catalog.sku_sequences", [], CounterRow),
        ("catalog.variant_daily_sales", [], Projection),
        ("catalog.variant_sales_stats", [], Projection),
        ("customers.customer_credit_entries", ["version"], Ledger),
        ("customers.customer_loyalty_entries", ["version"], Ledger),
        ("customers.customer_product_stats", [], Projection),
        ("customers.customer_stats", [], Projection),
        ("identity.auth_sessions", [], Infrastructure),
        ("identity.login_attempts", [], Infrastructure),
        ("identity.override_tokens", [], Infrastructure),
        ("identity.pin_attempts", [], Infrastructure),
        ("integrations.webhook_deliveries", [], "delivery queue rows written by the outbox fan-out and the delivery worker, purged after 30 days"),
        ("integrations.webhook_delivery_attempts", [], Ledger),
        ("inventory.stock_movements", [], Ledger),
        ("inventory.stock_reservations", [], "what a layaway holds of a variant, inserted when it starts and deleted when it completes or is cancelled"),
        ("inventory.stock_adjustment_counters", [], CounterRow),
        ("inventory.stock_document_counters", [], CounterRow),
        ("organization.terminal_pairing_codes", [], Infrastructure),
        ("platform.assets", [], "stored file metadata, immutable once written"),
        ("platform.audit_log", [], Ledger),
        ("platform.audit_archives", [], Ledger),
        ("platform.backups", [], Infrastructure),
        ("platform.idempotency_keys", [], Infrastructure),
        ("platform.inbox", [], Infrastructure),
        ("platform.outbox", [], Infrastructure),
        ("platform.rate_limit_counters", [], "rate limit window counters, upserted per request and purged after an hour by the worker"),
        ("platform.system_state", [], Infrastructure),
        ("purchasing.document_counters", [], CounterRow),
        ("reporting.export_jobs", [], Infrastructure),
        ("reporting.fact_projections", [], Projection),
        ("reporting.payments_daily_facts", [], Projection),
        ("reporting.payments_void_facts", [], Projection),
        ("reporting.sales_daily_facts", [], Projection),
        ("reporting.sales_void_facts", [], Projection),
        ("cash.__ef_migrations_history", [], EfHistory),
        ("catalog.__ef_migrations_history", [], EfHistory),
        ("customers.__ef_migrations_history", [], EfHistory),
        ("identity.__ef_migrations_history", [], EfHistory),
        ("integrations.__ef_migrations_history", [], EfHistory),
        ("sync.__ef_migrations_history", [], EfHistory),
        ("inventory.__ef_migrations_history", [], EfHistory),
        ("organization.__ef_migrations_history", [], EfHistory),
        ("platform.__ef_migrations_history", [], EfHistory),
        ("purchasing.__ef_migrations_history", [], EfHistory),
        ("reporting.__ef_migrations_history", [], EfHistory),
        ("sales.__ef_migrations_history", [], EfHistory),
        ("sales.payments", ["version"], "insert-only apart from the capture status (UPDATE is granted on status and updated_at only)"),
    ];

    private async Task<Dictionary<string, HashSet<string>>> ReadTablesAsync()
    {
        const string sql =
            """
            SELECT n.nspname || '.' || c.relname AS table_name, a.attname AS column_name
            FROM pg_class c
            JOIN pg_namespace n ON n.oid = c.relnamespace
            JOIN pg_attribute a ON a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped
            WHERE c.relkind IN ('r', 'p') AND NOT c.relispartition AND n.nspname = ANY(@schemas)
            """;
        var tables = new Dictionary<string, HashSet<string>>();
        await using var connection = new NpgsqlConnection(Fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("schemas", Schemas);
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            var table = reader.GetString(0);
            if (!tables.TryGetValue(table, out var columns))
            {
                columns = [];
                tables[table] = columns;
            }

            columns.Add(reader.GetString(1));
        }

        return tables;
    }

    [Fact]
    public async Task EveryTable_HasTheStandardAuditColumnsUnlessReviewedAndExempt()
    {
        var tables = await ReadTablesAsync();

        var offenders = new List<string>();
        foreach (var (table, columns) in tables.OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            var exemption = Exemptions.FirstOrDefault(entry => entry.Table == table);
            if (exemption.Table is not null && exemption.Columns.Length == 0)
            {
                continue;
            }

            offenders.AddRange(StandardColumns
                .Where(column => !columns.Contains(column) && (exemption.Table is null || !exemption.Columns.Contains(column)))
                .Select(column => $"{table}.{column}"));
        }

        Assert.True(offenders.Count == 0, "Tables missing standard audit columns (add them or review an exemption with a reason):" + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public async Task EveryExemption_StillMatchesARealTableAndColumn()
    {
        var tables = await ReadTablesAsync();

        var stale = new List<string>();
        foreach (var (table, columns, reason) in Exemptions)
        {
            Assert.False(string.IsNullOrWhiteSpace(reason), $"{table} has no reason");
            if (!tables.TryGetValue(table, out var actual))
            {
                stale.Add($"{table} (table no longer exists)");
                continue;
            }

            stale.AddRange(columns.Where(actual.Contains).Select(column => $"{table}.{column} (column exists now, drop the exemption)"));
        }

        Assert.True(stale.Count == 0, "Stale exemptions:" + Environment.NewLine + string.Join(Environment.NewLine, stale));
    }
}
