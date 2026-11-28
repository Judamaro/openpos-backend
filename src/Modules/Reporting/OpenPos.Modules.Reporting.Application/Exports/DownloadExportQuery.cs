// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Exports;

/// <summary>GET /exports/{job_id}/download.</summary>
/// <param name="JobId">The job.</param>
public sealed record DownloadExportQuery(Guid JobId) : IQuery<ExportDownload>;
