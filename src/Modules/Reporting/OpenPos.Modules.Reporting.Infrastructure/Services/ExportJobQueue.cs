// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Infrastructure.Services;

/// <summary>Queues export jobs whose file comes from an <see cref="IExportBundleDefinition"/> (the OSS-05 full export).</summary>
/// <param name="context">The module DbContext.</param>
/// <param name="actor">The caller.</param>
/// <param name="clock">The clock.</param>
internal sealed class ExportJobQueue(ReportingDbContext context, ICurrentActor actor, IClock clock) : IExportJobQueue
{
    /// <inheritdoc />
    public async Task<Guid> EnqueueBundleAsync(string bundle, string parametersJson, string fileKind, CancellationToken cancellationToken = default)
    {
        var job = ExportJob.Create(Guid.CreateVersion7(), bundle, parametersJson, fileKind, ',', "A4", 0, actor.UserId ?? Guid.Empty, clock.UtcNow);
        context.ExportJobs.Add(job);
        await context.SaveChangesAsync(cancellationToken);
        return job.Id;
    }
}
