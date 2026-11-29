// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Persistence;

/// <summary>Reference data of the module: the system customer "Consumidor final" (idempotent SQL).</summary>
internal static class CustomersSeed
{
    /// <summary>The idempotent SQL that inserts the system customer.</summary>
    public static readonly string SystemCustomerSql =
        $"""
        INSERT INTO customers.customers (id, type, full_name, is_system, status, marketing_opt_in, search_text, created_at, updated_at, created_by, version)
        VALUES ('{CustomerIds.ConsumidorFinal}', 'PERSON', 'Consumidor final', true, 'ACTIVE', false, 'consumidor final', now(), now(), NULL, 1)
        ON CONFLICT (id) DO NOTHING;
        """;

    /// <summary>Restores the system customer (integration tests wipe the table between tests).</summary>
    /// <param name="connectionString">The connection string.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the customer exists.</returns>
    public static async Task SeedAsync(string connectionString, CancellationToken cancellationToken = default)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(SystemCustomerSql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
