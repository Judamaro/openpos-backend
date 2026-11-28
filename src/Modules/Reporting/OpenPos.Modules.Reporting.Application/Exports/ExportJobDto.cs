// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Exports;

/// <summary>An export job as the API shows it (GET /exports/{job_id}).</summary>
/// <param name="JobId">The job.</param>
/// <param name="Report">The report name.</param>
/// <param name="Format">CSV or PDF.</param>
/// <param name="Status">PENDING, PROCESSING, COMPLETED, FAILED or EXPIRED.</param>
/// <param name="RowCount">The rows of the report.</param>
/// <param name="CreatedAt">When it was requested.</param>
/// <param name="CompletedAt">When it finished.</param>
/// <param name="ExpiresAt">When the download link expires.</param>
/// <param name="Error">The failure message, if it failed.</param>
/// <param name="DownloadUrl">The download path, once completed and not expired.</param>
public sealed record ExportJobDto(
    Guid JobId,
    string Report,
    string Format,
    string Status,
    int RowCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset? CompletedAt,
    DateTimeOffset? ExpiresAt,
    string? Error,
    string? DownloadUrl);
