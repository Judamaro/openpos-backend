// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Catalog.Domain;

/// <summary>Counters of a validation or application pass.</summary>
/// <param name="TotalRows">The rows read.</param>
/// <param name="ValidRows">The rows without errors.</param>
/// <param name="ErrorRows">The rows with errors.</param>
/// <param name="WarningRows">The rows with warnings.</param>
/// <param name="CreatedRows">The rows that created a product.</param>
/// <param name="UpdatedRows">The rows that updated a product.</param>
/// <param name="UnchangedRows">The rows that changed nothing.</param>
public sealed record ImportCounts(int TotalRows, int ValidRows, int ErrorRows, int WarningRows, int CreatedRows, int UpdatedRows, int UnchangedRows);
