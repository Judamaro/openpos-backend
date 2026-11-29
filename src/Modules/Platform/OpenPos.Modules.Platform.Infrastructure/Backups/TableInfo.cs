// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Backups;

/// <summary>A table that takes part in backups, with its columns (generated columns excluded) and an optional row filter.</summary>
/// <param name="Schema">The schema.</param>
/// <param name="Name">The table.</param>
/// <param name="Columns">The columns that can be copied.</param>
internal sealed record TableInfo(string Schema, string Name, IReadOnlyList<ManifestColumn> Columns)
{
    /// <summary>Gets the schema-qualified, quoted name.</summary>
    public string Qualified => $"{Quote(Schema)}.{Quote(Name)}";

    /// <summary>Gets the name as <c>schema.table</c>.</summary>
    public string Key => $"{Schema}.{Name}";

    /// <summary>Gets the row filter applied when dumping, or an empty string. The maintenance flag is never part of a backup.</summary>
    public string DumpFilter => Key == "platform.system_state" ? $" WHERE key <> '{SystemStateKeys.MaintenanceMode}'" : string.Empty;

    /// <summary>Quotes an identifier.</summary>
    /// <param name="identifier">The identifier.</param>
    /// <returns>The identifier between double quotes.</returns>
    public static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    /// <summary>Builds the quoted, comma-separated column list.</summary>
    /// <param name="columns">The columns.</param>
    /// <returns>The list.</returns>
    public static string ColumnList(IEnumerable<ManifestColumn> columns) => string.Join(", ", columns.Select(column => Quote(column.Name)));
}
