// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Infrastructure.Services;

/// <summary>
/// Work queue of the asynchronous exports (REP-02 RN-3). <c>reporting.export_jobs</c> is the queue: claiming uses <c>FOR UPDATE SKIP LOCKED</c>, so
/// several workers never take the same job, and a claim older than 30 minutes is considered abandoned. A job runs as the user that asked for it,
/// rebuilds the report by name through its <see cref="IReportDefinition"/>, stores the file as an asset, publishes <c>export.completed</c> and expires
/// 24 hours later.
/// </summary>
/// <param name="scopes">Creates the scope of each job.</param>
/// <param name="logger">The logger.</param>
internal sealed class ExportJobProcessor(IServiceScopeFactory scopes, ILogger<ExportJobProcessor> logger)
{
    private static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(30);

    /// <summary>Builds the pending jobs, one after the other.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of jobs handled (completed or failed).</returns>
    public async Task<int> ProcessPendingAsync(CancellationToken cancellationToken = default)
    {
        await ReleaseStaleClaimsAsync(cancellationToken);
        var handled = 0;
        while (await ClaimAsync(cancellationToken) is { } claim)
        {
            await ProcessAsync(claim, cancellationToken);
            handled++;
        }

        return handled;
    }

    /// <summary>Marks the exports whose 24 hours passed as expired and deletes their files.</summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The number of expired exports.</returns>
    public async Task<int> ExpireAsync(CancellationToken cancellationToken = default)
    {
        await using var scope = scopes.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<IDbSession>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var assets = scope.ServiceProvider.GetRequiredService<IAssetStore>();
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);
        var expired = (await session.QueryAsync<Guid?>(
            "SELECT asset_id FROM reporting.export_jobs WHERE status = 'COMPLETED' AND expires_at <= now() FOR UPDATE",
            null,
            cancellationToken)).ToList();
        await session.ExecuteAsync("UPDATE reporting.export_jobs SET status = 'EXPIRED', asset_id = NULL WHERE status = 'COMPLETED' AND expires_at <= now()", null, cancellationToken);
        foreach (var assetId in expired.Where(id => id is not null))
        {
            await assets.DeleteAsync(assetId!.Value, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return expired.Count;
    }

    private async Task ReleaseStaleClaimsAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<IDbSession>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);
        await session.ExecuteAsync(
            "UPDATE reporting.export_jobs SET status = 'PENDING', claimed_at = NULL WHERE status = 'PROCESSING' AND claimed_at < @cutoff",
            new { cutoff = DateTime.UtcNow - StaleAfter },
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<Claim?> ClaimAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<IDbSession>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await using var transaction = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);
        var claim = await session.QuerySingleOrDefaultAsync<Claim>(
            """
            WITH next AS (
                SELECT id FROM reporting.export_jobs WHERE status = 'PENDING' ORDER BY created_at, id FOR UPDATE SKIP LOCKED LIMIT 1)
            UPDATE reporting.export_jobs j SET status = 'PROCESSING', claimed_at = now()
              FROM next WHERE j.id = next.id
            RETURNING j.id AS Id, j.report AS Report, CAST(j.params AS text) AS Params, j.format AS Format, j.delimiter AS Delimiter, j.page_size AS PageSize,
                      j.row_count AS RowCount, j.created_by AS CreatedBy
            """,
            null,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return claim;
    }

    private async Task ProcessAsync(Claim claim, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            if (scope.ServiceProvider.GetRequiredService<ICurrentActor>() is IActorImpersonation impersonation)
            {
                impersonation.ActAs(claim.CreatedBy, null);
            }

            var session = scope.ServiceProvider.GetRequiredService<IDbSession>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            var exporter = scope.ServiceProvider.GetRequiredService<ITabularExporter>();
            var assets = scope.ServiceProvider.GetRequiredService<IAssetStore>();
            var events = scope.ServiceProvider.GetRequiredService<IEventBus>();
            var clock = scope.ServiceProvider.GetRequiredService<IClock>();
            var bundleDefinition = scope.ServiceProvider.GetServices<IExportBundleDefinition>().FirstOrDefault(candidate => candidate.Name == claim.Report);
            var definition = bundleDefinition is null
                ? scope.ServiceProvider.GetServices<IReportDefinition>().FirstOrDefault(candidate => candidate.Name == claim.Report)
                    ?? throw new InvalidOperationException($"No report definition named '{claim.Report}'.")
                : null;

            await using var transaction = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);
            ExportedFile file;
            int rows;
            if (bundleDefinition is not null)
            {
                var bundle = await bundleDefinition.BuildAsync(claim.Params, cancellationToken);
                file = bundle.File;
                rows = bundle.RecordCount;
            }
            else
            {
                Result<TabularReport> report = await definition!.BuildAsync(claim.Params, cancellationToken);
                if (report.IsFailure)
                {
                    throw new InvalidOperationException($"{report.Error.Code}: {report.Error.Detail}");
                }

                var options = new ReportExportOptions(
                    claim.Format == "PDF" ? ExportFormat.Pdf : ExportFormat.Csv,
                    claim.Delimiter.Length > 0 ? claim.Delimiter[0] : ',',
                    claim.PageSize == "LETTER" ? PdfPageSize.Letter : PdfPageSize.A4);
                file = options.Render(exporter, report.Value);
                rows = report.Value.Rows.Count;
            }

            var asset = await assets.SaveAsync(file.Content, file.ContentType, cancellationToken);
            var now = clock.UtcNow;
            var expiresAt = now.Add(ExportJob.Retention);
            // Only a job this worker still holds completes: one retired (or failed) while it ran keeps that state and its file is discarded.
            var completed = await session.ExecuteAsync(
                """
                UPDATE reporting.export_jobs
                   SET status = 'COMPLETED', asset_id = @assetId, file_name = @fileName, content_type = @contentType, row_count = @rows,
                       completed_at = @now, expires_at = @expiresAt, error = NULL,
                       params = CASE WHEN @isBundle THEN '{}'::jsonb ELSE params END
                 WHERE id = @id AND status = 'PROCESSING'
                """,
                new { id = claim.Id, assetId = asset.Id, fileName = file.FileName, contentType = file.ContentType, rows, isBundle = bundleDefinition is not null, now = now.UtcDateTime, expiresAt = expiresAt.UtcDateTime },
                cancellationToken);
            if (completed == 0)
            {
                logger.LogWarning("Export job {JobId} left PROCESSING while it was built; its file is discarded", claim.Id);
                await assets.DeleteAsync(asset.Id, cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                return;
            }

            await events.PublishAsync(new ExportCompleted(claim.Id, claim.Report, claim.Format, rows, claim.CreatedBy, expiresAt), null, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Export job {JobId} failed", claim.Id);
            await using var scope = scopes.CreateAsyncScope();
            var session = scope.ServiceProvider.GetRequiredService<IDbSession>();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
            await using var transaction = await unitOfWork.BeginAsync(cancellationToken: CancellationToken.None);
            await session.ExecuteAsync(
                "UPDATE reporting.export_jobs SET status = 'FAILED', error = @error, completed_at = now(), params = CASE WHEN format = 'ZIP' THEN '{}'::jsonb ELSE params END WHERE id = @id",
                new { id = claim.Id, error = exception.Message.Length > 1900 ? exception.Message[..1900] : exception.Message },
                CancellationToken.None);
            await transaction.CommitAsync(CancellationToken.None);
        }
    }

    private sealed class Claim
    {
        public Guid Id { get; set; }

        public string Report { get; set; } = string.Empty;

        public string Params { get; set; } = "{}";

        public string Format { get; set; } = string.Empty;

        public string Delimiter { get; set; } = ",";

        public string PageSize { get; set; } = "A4";

        public int RowCount { get; set; }

        public Guid CreatedBy { get; set; }
    }
}
