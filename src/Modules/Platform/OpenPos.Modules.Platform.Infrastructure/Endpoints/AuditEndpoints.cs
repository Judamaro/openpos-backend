// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Endpoints;

/// <summary>Minimal API endpoints of the audit trail (SEG-01): query, chain verification, export and the archives of old months.</summary>
internal static class AuditEndpoints
{
    /// <summary>Maps the audit endpoints.</summary>
    /// <param name="endpoints">The route builder.</param>
    public static void MapAuditEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var audit = endpoints.MapGroup("/audit").WithTags("Audit");

        audit.MapGet(string.Empty, async (
                    [FromQuery(Name = "actor_id")] Guid? actorId,
                    [FromQuery(Name = "action")] string? action,
                    [FromQuery(Name = "entity_type")] string? entityType,
                    [FromQuery(Name = "entity_id")] string? entityId,
                    [FromQuery(Name = "from")] DateTimeOffset? from,
                    [FromQuery(Name = "to")] DateTimeOffset? to,
                    [FromQuery(Name = "cursor")] string? cursor,
                    [FromQuery(Name = "limit")] int? limit,
                    [FromQuery(Name = "sort")] string? sort,
                    IDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                (await dispatcher.Query(new ListAuditQuery(new AuditFilter(actorId, action, entityType, entityId, from, to), cursor, limit, sort), cancellationToken)).ToHttpResult())
            .WithSummary("Audit trail, newest first, filtered by actor, action, entity and range, with cursor pagination")
            .WithSort(AuditReader.Sort.Description)
            .RequirePermission(PermissionCodes.AuditRead);

        audit.MapGet("/verify", async (
                    [FromQuery(Name = "from")] DateTimeOffset? from,
                    [FromQuery(Name = "to")] DateTimeOffset? to,
                    IDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
                (await dispatcher.Query(new VerifyAuditChainQuery(from, to), cancellationToken)).ToHttpResult(result => Results.Ok(AuditVerificationDto.From(result))))
            .WithSummary("Walks the hash chain of the range and reports { valid, first_broken_id, checked }; always 200, even when the chain is broken")
            .RequirePermission(PermissionCodes.AuditRead);

        audit.MapGet("/export", async (
                    [FromQuery(Name = "actor_id")] Guid? actorId,
                    [FromQuery(Name = "action")] string? action,
                    [FromQuery(Name = "entity_type")] string? entityType,
                    [FromQuery(Name = "entity_id")] string? entityId,
                    [FromQuery(Name = "from")] DateTimeOffset? from,
                    [FromQuery(Name = "to")] DateTimeOffset? to,
                    [FromQuery(Name = "format")] string? format,
                    [FromQuery(Name = "delimiter")] string? delimiter,
                    [FromQuery(Name = "page_size")] string? pageSize,
                    IDispatcher dispatcher,
                    CancellationToken cancellationToken) =>
            {
                var options = ReportExportOptions.Parse(string.IsNullOrWhiteSpace(format) || format.Equals("json", StringComparison.OrdinalIgnoreCase) ? "csv" : format, delimiter, pageSize);
                if (options.IsFailure)
                {
                    return options.Error.ToProblem();
                }

                var result = await dispatcher.Query(new ExportAuditQuery(new AuditFilter(actorId, action, entityType, entityId, from, to), options.Value!), cancellationToken);
                return result.ToHttpResult(outcome => outcome.File is { } file
                    ? Results.File(file.Content, file.ContentType, file.FileName)
                    : Results.Accepted($"/api/v1/exports/{outcome.JobId}", new { job_id = outcome.JobId, status = "PENDING", status_url = $"/api/v1/exports/{outcome.JobId}" }));
            })
            .WithSummary("Exports the filtered audit trail as csv (or pdf); needs audit.export and is itself audited; more than 10,000 rows: 202 with an export job")
            .WithErrorCodes(ErrorCodes.ValidationFailed)
            .RequirePermission(PermissionCodes.AuditExport);

        audit.MapGet("/archives", async (IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.Query(new ListAuditArchivesQuery(), cancellationToken)).ToHttpResult())
            .WithSummary("Months of the audit trail archived (compressed and signed with HMAC-SHA256) after the retention window; the rows stay in the database")
            .RequirePermission(PermissionCodes.AuditRead);

        audit.MapGet("/archives/{archiveId:guid}/download", async (Guid archiveId, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.Query(new DownloadAuditArchiveQuery(archiveId), cancellationToken))
                    .ToHttpResult(file => Results.File(file.Content.Content, "application/gzip", file.FileName)))
            .WithSummary("Downloads the gzip file (JSON lines) of one archived month; audited")
            .RequirePermission(PermissionCodes.AuditExport);
    }
}
