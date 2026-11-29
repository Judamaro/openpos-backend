// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Export;

/// <summary>Queues the full export (OSS-05) as an export job and audits the request. The password is never stored: only the key derived from it, until the job finishes.</summary>
/// <param name="queue">The export job queue.</param>
/// <param name="audit">The audit trail.</param>
internal sealed class ExportAllHandler(IExportJobQueue queue, IAuditLog audit) : ICommandHandler<ExportAllCommand, ExportAllAcceptedDto>
{
    /// <inheritdoc />
    public async Task<Result<ExportAllAcceptedDto>> Handle(ExportAllCommand command, CancellationToken cancellationToken)
    {
        var parameters = string.IsNullOrEmpty(command.Password) ? ExportAllParameters.Plain : ExportAllParameters.FromPassword(command.Password);
        var jobId = await queue.EnqueueBundleAsync(ExportAllBundle.Name, parameters.ToJson(), "ZIP", cancellationToken);
        await audit.RecordAsync(
            new AuditEntry("system.data.export_all.requested", "export_job", jobId.ToString(), After: new { job_id = jobId, encrypted = parameters.Encrypted }),
            cancellationToken);
        return new ExportAllAcceptedDto(jobId, "PENDING", $"/api/v1/exports/{jobId}");
    }
}
