// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Endpoints;

/// <summary>Minimal API endpoints of system-wide operations (OSS-05).</summary>
internal static class SystemEndpoints
{
    /// <summary>Maps the system endpoints.</summary>
    /// <param name="endpoints">The route builder.</param>
    public static void MapSystemEndpoints(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapPost("/system/export-all", async ([FromBody] ExportAllCommand? command, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.Send(command ?? new ExportAllCommand(null), cancellationToken))
                    .ToHttpResult(accepted => Results.Accepted(accepted.StatusUrl, accepted)))
            .WithTags("System")
            .WithSummary("Queues the full data export (OSS-05): a ZIP with one CSV per entity, manifest.json, schema.json and the assets, without secrets. Optional password encrypts it with AES-256-GCM. 202 with a job; download it from /exports/{job_id}/download")
            .WithErrorCodes(ErrorCodes.ValidationFailed)
            .RequirePermission(PermissionCodes.SystemDataExportAll);
}
