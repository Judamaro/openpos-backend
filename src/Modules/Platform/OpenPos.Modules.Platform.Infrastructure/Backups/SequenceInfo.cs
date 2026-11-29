// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Backups;

/// <summary>A sequence that feeds a column (identity or serial); restores move it past the loaded values.</summary>
/// <param name="SequenceSchema">The schema of the sequence.</param>
/// <param name="Sequence">The sequence.</param>
/// <param name="Table">The table that owns the column.</param>
/// <param name="Column">The column.</param>
internal sealed record SequenceInfo(string SequenceSchema, string Sequence, TableInfo Table, string Column);
