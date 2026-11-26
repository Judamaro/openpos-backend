// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text.Json;
using Npgsql;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Infrastructure.Migrations;
using OpenPos.Modules.Identity.Domain;
using OpenPos.Modules.Identity.Infrastructure.Persistence;

namespace OpenPos.Modules.Identity.Infrastructure.Seed;

/// <summary>
/// Seeds the permission catalog (Annex A), the three system roles and the default security settings. Idempotent and run after every
/// migration, so permissions introduced by later phases appear without a migration:
/// <list type="bullet">
/// <item>the catalog is upserted (module, description and sensitivity follow the code);</item>
/// <item>a missing system role is created with the mapping of <see cref="SystemRoles"/>;</item>
/// <item><c>admin</c> always receives every permission;</item>
/// <item>supervisor and cajero only receive permissions that are new to the catalog in this run, so edits made by administrators survive.</item>
/// </list>
/// </summary>
internal static class IdentitySeeder
{
    public static async Task SeedAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        var newPermissions = new HashSet<string>(StringComparer.Ordinal);
        foreach (var permission in PermissionCatalog.All)
        {
            await using var command = new NpgsqlCommand(
                """
                INSERT INTO identity.permissions (code, module, description, is_sensitive) VALUES (@code, @module, @description, @sensitive)
                ON CONFLICT (code) DO UPDATE SET module = EXCLUDED.module, description = EXCLUDED.description, is_sensitive = EXCLUDED.is_sensitive
                RETURNING (xmax = 0)
                """,
                connection,
                transaction);
            command.Parameters.AddWithValue("code", permission.Code);
            command.Parameters.AddWithValue("module", permission.Module);
            command.Parameters.AddWithValue("description", permission.Description);
            command.Parameters.AddWithValue("sensitive", permission.IsSensitive);
            if ((bool)(await command.ExecuteScalarAsync(cancellationToken))!)
            {
                newPermissions.Add(permission.Code);
            }
        }

        foreach (var role in SystemRoles.All)
        {
            await using var insert = new NpgsqlCommand(
                """
                INSERT INTO identity.roles (id, code, name, is_system, limits, version, created_at, updated_at)
                VALUES (@id, @code, @name, true, CAST(@limits AS jsonb), 1, now(), now())
                ON CONFLICT (id) DO NOTHING
                """,
                connection,
                transaction);
            insert.Parameters.AddWithValue("id", role.Id);
            insert.Parameters.AddWithValue("code", role.Code);
            insert.Parameters.AddWithValue("name", role.Name);
            insert.Parameters.AddWithValue("limits", JsonSerializer.Serialize(role.Limits));
            var created = await insert.ExecuteNonQueryAsync(cancellationToken) == 1;

            // New role: its whole mapping. Existing admin: everything. Other existing roles: only what is new to the catalog.
            var toGrant = created ? role.Permissions : role.Code == SystemRoles.AdminCode ? role.Permissions : role.Permissions.Where(newPermissions.Contains).ToList();
            foreach (var code in toGrant)
            {
                await using var grant = new NpgsqlCommand(
                    "INSERT INTO identity.role_permissions (role_id, permission_code) VALUES (@role, @code) ON CONFLICT DO NOTHING",
                    connection,
                    transaction);
                grant.Parameters.AddWithValue("role", role.Id);
                grant.Parameters.AddWithValue("code", code);
                await grant.ExecuteNonQueryAsync(cancellationToken);
            }
        }

        await using (var settings = new NpgsqlCommand(
            """
            INSERT INTO identity.security_settings (id, min_length, lockout_threshold, lockout_window_minutes, lockout_duration_minutes, require2fa_for_admins, version, created_at, updated_at)
            VALUES (@id, 10, 5, 15, 15, false, 1, now(), now())
            ON CONFLICT (id) DO NOTHING
            """,
            connection,
            transaction))
        {
            settings.Parameters.AddWithValue("id", SecuritySettings.SingletonId);
            await settings.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }
}

/// <summary>Applies the EF migrations of the module and then its seed data. Runs after Organization (order 101).</summary>
internal sealed class IdentityModuleMigrator : IModuleMigrator
{
    public const int Order = 101;

    private readonly EfModuleMigrator<IdentityDbContext> _ef = new("Identity", Order, IdentityDbContext.SchemaName);

    public string Module => "Identity";

    int IModuleMigrator.Order => Order;

    public async Task MigrateAsync(string connectionString, CancellationToken cancellationToken)
    {
        await _ef.MigrateAsync(connectionString, cancellationToken);
        await IdentitySeeder.SeedAsync(connectionString, cancellationToken);
    }

    public Task<bool> IsUpToDateAsync(string connectionString, CancellationToken cancellationToken) =>
        _ef.IsUpToDateAsync(connectionString, cancellationToken);
}
