// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Reports;

/// <summary>The result of a report endpoint: JSON, a file, or the export job that will produce the file.</summary>
/// <param name="Body">The JSON body, when no export was asked for.</param>
/// <param name="File">The file of a synchronous export.</param>
/// <param name="JobId">The job of an asynchronous export (HTTP 202).</param>
public sealed record ReportResponse(ReportResultDto? Body, ExportedFile? File, Guid? JobId);
