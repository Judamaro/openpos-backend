// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Globalization;
using System.Reflection;
using Npgsql;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Infrastructure.Migrations;
using OpenPos.Modules.Organization.Infrastructure.Persistence;

namespace OpenPos.Modules.Organization.Infrastructure.Seed;

/// <summary>
/// Reference data of the Organization module: the ISO 4217 currency list (embedded <c>iso4217.csv</c>) and the cash denominations of
/// COP and USD. Idempotent (<c>ON CONFLICT DO NOTHING</c>), so it runs after every migration without touching what administrators changed.
/// COP is seeded with 0 minor units as the spec requires (ISO 4217 lists 2, but the peso has no circulating cents).
/// </summary>
internal static class OrganizationSeeder
{
    private static readonly (string Currency, decimal Value, string Kind)[] Denominations =
    [
        ("COP", 100000m, "BILL"), ("COP", 50000m, "BILL"), ("COP", 20000m, "BILL"), ("COP", 10000m, "BILL"), ("COP", 5000m, "BILL"), ("COP", 2000m, "BILL"),
        ("COP", 1000m, "COIN"), ("COP", 500m, "COIN"), ("COP", 200m, "COIN"), ("COP", 100m, "COIN"), ("COP", 50m, "COIN"),
        ("USD", 100m, "BILL"), ("USD", 50m, "BILL"), ("USD", 20m, "BILL"), ("USD", 10m, "BILL"), ("USD", 5m, "BILL"), ("USD", 2m, "BILL"), ("USD", 1m, "BILL"),
        ("USD", 1m, "COIN"), ("USD", 0.50m, "COIN"), ("USD", 0.25m, "COIN"), ("USD", 0.10m, "COIN"), ("USD", 0.05m, "COIN"), ("USD", 0.01m, "COIN"),
    ];

    public static async Task SeedAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        foreach (var (code, name, minorUnits, symbol) in ReadCurrencies())
        {
            await using var command = new NpgsqlCommand(
                """
                INSERT INTO organization.currencies (code, name, minor_units, symbol) VALUES (@code, @name, @minor, @symbol)
                ON CONFLICT (code) DO NOTHING
                """,
                connection,
                transaction);
            command.Parameters.AddWithValue("code", code);
            command.Parameters.AddWithValue("name", name);
            command.Parameters.AddWithValue("minor", minorUnits);
            command.Parameters.AddWithValue("symbol", symbol);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        foreach (var (currency, value, kind) in Denominations)
        {
            await using var command = new NpgsqlCommand(
                """
                INSERT INTO organization.currency_denominations (id, currency_code, value, kind) VALUES (@id, @currency, @value, @kind)
                ON CONFLICT (currency_code, value, kind) DO NOTHING
                """,
                connection,
                transaction);
            command.Parameters.AddWithValue("id", Guid.CreateVersion7());
            command.Parameters.AddWithValue("currency", currency);
            command.Parameters.AddWithValue("value", value);
            command.Parameters.AddWithValue("kind", kind);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    internal static IReadOnlyList<(string Code, string Name, int MinorUnits, string Symbol)> ReadCurrencies()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var resource = assembly.GetManifestResourceNames().Single(n => n.EndsWith("iso4217.csv", StringComparison.Ordinal));
        using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
        var result = new List<(string, string, int, string)>();
        _ = reader.ReadLine(); // header
        while (reader.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            var fields = ParseCsvLine(line);
            result.Add((fields[0], fields[1], int.Parse(fields[2], CultureInfo.InvariantCulture), fields[3]));
        }

        return result;
    }

    private static List<string> ParseCsvLine(string line)
    {
        var fields = new List<string>();
        var current = new System.Text.StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    quoted = false;
                }
                else
                {
                    current.Append(c);
                }
            }
            else if (c == '"')
            {
                quoted = true;
            }
            else if (c == ',')
            {
                fields.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        fields.Add(current.ToString());
        return fields;
    }
}

/// <summary>Applies the EF migrations of the module and then its reference data.</summary>
internal sealed class OrganizationModuleMigrator : IModuleMigrator
{
    private readonly EfModuleMigrator<OrganizationDbContext> _ef = new("Organization", Order, OrganizationDbContext.SchemaName);

    public const int Order = 100;

    public string Module => "Organization";

    int IModuleMigrator.Order => Order;

    public async Task MigrateAsync(string connectionString, CancellationToken cancellationToken)
    {
        await _ef.MigrateAsync(connectionString, cancellationToken);
        await OrganizationSeeder.SeedAsync(connectionString, cancellationToken);
    }

    public Task<bool> IsUpToDateAsync(string connectionString, CancellationToken cancellationToken) =>
        _ef.IsUpToDateAsync(connectionString, cancellationToken);
}
