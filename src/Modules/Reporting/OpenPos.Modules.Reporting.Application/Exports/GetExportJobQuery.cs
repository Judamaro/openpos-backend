// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Exports;

/// <summary>GET /exports/{job_id}.</summary>
/// <param name="JobId">The job.</param>
public sealed record GetExportJobQuery(Guid JobId) : IQuery<ExportJobDto>;
