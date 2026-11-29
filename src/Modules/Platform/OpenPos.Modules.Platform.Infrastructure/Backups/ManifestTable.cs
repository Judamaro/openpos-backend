// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Backups;

/// <summary>A table inside a backup: the binary COPY stream stored as one ZIP entry.</summary>
/// <param name="Schema">The schema.</param>
/// <param name="Name">The table.</param>
/// <param name="File">The ZIP entry that holds the stream.</param>
/// <param name="Rows">Rows in the dump.</param>
/// <param name="Bytes">Size of the stream.</param>
/// <param name="Sha256">SHA-256 of the stream.</param>
/// <param name="Columns">The columns, in stream order.</param>
internal sealed record ManifestTable(string Schema, string Name, string File, long Rows, long Bytes, string Sha256, IReadOnlyList<ManifestColumn> Columns);
