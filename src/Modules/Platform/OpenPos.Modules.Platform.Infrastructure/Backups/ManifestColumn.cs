// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Backups;

/// <summary>A column of a dumped table, in the order of the binary COPY stream.</summary>
/// <param name="Name">The column name.</param>
/// <param name="Type">The PostgreSQL type as <c>format_type</c> prints it.</param>
internal sealed record ManifestColumn(string Name, string Type);
