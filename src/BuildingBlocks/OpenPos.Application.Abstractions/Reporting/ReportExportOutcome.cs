// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Application.Abstractions.Reporting;

/// <summary>Result of an export: the file (synchronous) or the job that will produce it (asynchronous, more than the row limit).</summary>
/// <param name="File">The file, or null when a job was created.</param>
/// <param name="JobId">The export job, or null when the file is ready.</param>
/// <param name="RowCount">Rows of the report.</param>
public sealed record ReportExportOutcome(ExportedFile? File, Guid? JobId, int RowCount);
