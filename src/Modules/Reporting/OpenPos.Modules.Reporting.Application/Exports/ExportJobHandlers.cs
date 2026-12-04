// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Exports;

/// <summary>
/// Handlers of GET /exports/{job_id} and /download (REP-02 RN-3). A job is only visible to the user that asked for it. The file is kept for 24 hours:
/// after that the download answers 410 <c>EXPORT_EXPIRED</c>; before the worker finished it answers 409 <c>EXPORT_NOT_READY</c>.
/// </summary>
/// <param name="jobs">The jobs.</param>
/// <param name="assets">The asset store.</param>
/// <param name="actor">The caller.</param>
/// <param name="clock">The clock.</param>
/// <param name="permissions">The permissions of the caller.</param>
/// <param name="access">Rechecks the read permission and branch scope of margin and inventory valuation jobs.</param>
/// <param name="audit">The audit trail (a margin download is a margin read).</param>
internal sealed class ExportJobHandlers(IExportJobReader jobs, IAssetStore assets, ICurrentActor actor, IClock clock, IPermissionEvaluator permissions, ReportAccess access, IAuditLog audit) :
    IQueryHandler<GetExportJobQuery, ExportJobDto>,
    IQueryHandler<DownloadExportQuery, ExportDownload>
{
    /// <inheritdoc />
    public async Task<Result<ExportJobDto>> Handle(GetExportJobQuery query, CancellationToken cancellationToken)
    {
        var job = await jobs.GetAsync(query.JobId, cancellationToken);
        if (job is null || job.CreatedBy != actor.UserId)
        {
            return ReportingErrors.ExportNotFound();
        }

        if (!permissions.Has(ExportPermissions.For(job.Report)) || !await StillAllowedAsync(job, cancellationToken))
        {
            return ReportingErrors.ExportNotFound();
        }

        var expired = job.IsExpired(clock.UtcNow);
        var status = expired ? ExportJobStatus.Expired : job.Status;
        return new ExportJobDto(
            job.Id,
            job.Report,
            job.Format,
            status.ToString().ToUpperInvariant(),
            job.RowCount,
            job.CreatedAt,
            job.CompletedAt,
            job.ExpiresAt,
            job.Error,
            job.IsDownloadable(clock.UtcNow) ? $"/api/v1/exports/{job.Id}/download" : null);
    }

    /// <inheritdoc />
    public async Task<Result<ExportDownload>> Handle(DownloadExportQuery query, CancellationToken cancellationToken)
    {
        var job = await jobs.GetAsync(query.JobId, cancellationToken);
        if (job is null || job.CreatedBy != actor.UserId)
        {
            return ReportingErrors.ExportNotFound();
        }

        if (!permissions.Has(ExportPermissions.For(job.Report)) || !await StillAllowedAsync(job, cancellationToken))
        {
            return ReportingErrors.ExportNotFound();
        }

        if (job.IsExpired(clock.UtcNow))
        {
            return ReportingErrors.ExportExpired();
        }

        if (job.Status != ExportJobStatus.Completed || job.AssetId is not { } assetId)
        {
            return ReportingErrors.ExportNotReady(job.Status.ToString().ToUpperInvariant());
        }

        var content = await assets.OpenAsync(assetId, cancellationToken);
        if (content is null)
        {
            return ReportingErrors.ExportExpired();
        }

        if (job.Report == "margin")
        {
            try
            {
                await audit.RecordAsync(
                    new AuditEntry(PermissionCodes.ReportsMarginRead, "report", "margin", After: new { job_id = job.Id, format = job.Format, delivered = "download" }),
                    cancellationToken);
            }
            catch
            {
                // The file is only handed over once the read is on the audit trail; otherwise its stream is closed here.
                await content.DisposeAsync();
                throw;
            }
        }

        return new ExportDownload(content, job.FileName ?? $"export-{job.Id:N}");
    }

    // Margin and inventory valuation are rechecked against the branches stored with the job: the creator may have lost the role or the branch since.
    private async Task<bool> StillAllowedAsync(ExportJob job, CancellationToken cancellationToken)
    {
        if (ReportAccess.ReadPermissionOf(job.Report) is not { } permission)
        {
            return true;
        }

        IReadOnlyList<Guid>? branchIds = job.Report == "margin"
            ? ReportParameters.FromJson(job.Params).BranchIds
            : InventoryValuationParameters.FromJson(job.Params).BranchIds;
        return (await access.EnsureStillAllowedAsync(permission, branchIds, cancellationToken)).IsSuccess;
    }
}
