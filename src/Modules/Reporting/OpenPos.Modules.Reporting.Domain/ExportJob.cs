// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Domain;

/// <summary>An asynchronous export (REP-02 RN-3): a report with more rows than the synchronous limit, built by the worker and kept for 24 hours.</summary>
public sealed class ExportJob
{
    /// <summary>How long a finished export can be downloaded.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromHours(24);

    /// <summary>Required by Entity Framework Core.</summary>
    private ExportJob()
    {
    }

    /// <summary>Gets the identifier.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the report name.</summary>
    public string Report { get; private set; } = string.Empty;

    /// <summary>Gets the effective report parameters as JSON.</summary>
    public string Params { get; private set; } = "{}";

    /// <summary>Gets the file format: <c>CSV</c> or <c>PDF</c>.</summary>
    public string Format { get; private set; } = string.Empty;

    /// <summary>Gets the CSV delimiter.</summary>
    public string Delimiter { get; private set; } = ",";

    /// <summary>Gets the PDF paper size: <c>A4</c> or <c>LETTER</c>.</summary>
    public string PageSize { get; private set; } = "A4";

    /// <summary>Gets the status.</summary>
    public ExportJobStatus Status { get; private set; }

    /// <summary>Gets the rows of the report (known when the job is created).</summary>
    public int RowCount { get; private set; }

    /// <summary>Gets the asset that holds the file once completed.</summary>
    public Guid? AssetId { get; private set; }

    /// <summary>Gets the file name offered on download.</summary>
    public string? FileName { get; private set; }

    /// <summary>Gets the media type of the file.</summary>
    public string? ContentType { get; private set; }

    /// <summary>Gets the failure message.</summary>
    public string? Error { get; private set; }

    /// <summary>Gets when the download link expires.</summary>
    public DateTimeOffset? ExpiresAt { get; private set; }

    /// <summary>Gets the user that asked for the export.</summary>
    public Guid CreatedBy { get; private set; }

    /// <summary>Gets when the job was created.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Gets when the job finished (completed or failed).</summary>
    public DateTimeOffset? CompletedAt { get; private set; }

    /// <summary>Gets when a worker claimed the job.</summary>
    public DateTimeOffset? ClaimedAt { get; private set; }

    /// <summary>Creates a pending job.</summary>
    /// <param name="id">The identifier.</param>
    /// <param name="report">The report name.</param>
    /// <param name="parameters">The effective parameters as JSON.</param>
    /// <param name="format">CSV or PDF.</param>
    /// <param name="delimiter">The CSV delimiter.</param>
    /// <param name="pageSize">A4 or LETTER.</param>
    /// <param name="rowCount">The rows of the report.</param>
    /// <param name="createdBy">The requester.</param>
    /// <param name="now">The current instant.</param>
    /// <returns>The job.</returns>
    public static ExportJob Create(Guid id, string report, string parameters, string format, char delimiter, string pageSize, int rowCount, Guid createdBy, DateTimeOffset now) => new()
    {
        Id = id,
        Report = report,
        Params = parameters,
        Format = format,
        Delimiter = delimiter.ToString(),
        PageSize = pageSize,
        Status = ExportJobStatus.Pending,
        RowCount = rowCount,
        CreatedBy = createdBy,
        CreatedAt = now,
    };

    /// <summary>Whether the file can still be downloaded at an instant.</summary>
    /// <param name="now">The instant.</param>
    /// <returns>True when the job is completed and the link has not expired.</returns>
    public bool IsDownloadable(DateTimeOffset now) => Status == ExportJobStatus.Completed && ExpiresAt is { } expires && now < expires;

    /// <summary>Tells whether the 24-hour window is over.</summary>
    /// <param name="now">The instant.</param>
    /// <returns>True when the link expired.</returns>
    public bool IsExpired(DateTimeOffset now) => Status == ExportJobStatus.Expired || (ExpiresAt is { } expires && now >= expires);
}
