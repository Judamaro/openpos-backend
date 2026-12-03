// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Import;

/// <summary>One table an import loads: the live table, the CSV file of the bundle, the columns it carries and the temporary defaults of the secret columns it lacks.</summary>
/// <param name="Table">The live table.</param>
/// <param name="File">The data file in the manifest.</param>
/// <param name="Columns">The columns of the CSV header, in file order.</param>
/// <param name="TemporaryDefaults">SQL default expressions per column that the export dropped (a secret that is mandatory in the table); they only exist while the data loads.</param>
internal sealed record ImportTable(TableInfo Table, ExportManifestFile File, IReadOnlyList<string> Columns, IReadOnlyDictionary<string, string> TemporaryDefaults);
