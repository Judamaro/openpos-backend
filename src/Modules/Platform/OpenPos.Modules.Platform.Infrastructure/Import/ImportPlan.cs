// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Import;

/// <summary>What a validated export bundle will load: the tables in dependency order, the tables to empty and the assets.</summary>
/// <param name="Tables">The tables to load, parents before children.</param>
/// <param name="TablesToEmpty">Every table that is emptied before the load: the loaded ones and the entities that are never imported (API keys).</param>
/// <param name="Assets">The asset files of the bundle.</param>
/// <param name="Rows">Rows over every loaded table.</param>
internal sealed record ImportPlan(IReadOnlyList<ImportTable> Tables, IReadOnlyList<TableInfo> TablesToEmpty, IReadOnlyList<ExportManifestFile> Assets, long Rows);
