// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Infrastructure.Jobs;

/// <summary>Polls <c>export_jobs</c> every three seconds and builds the pending exports (REP-02 RN-3).</summary>
/// <param name="processor">The export processor.</param>
internal sealed class ExportJobsPollingJob(ExportJobProcessor processor) : IScheduledJob
{
    /// <inheritdoc />
    public string Name => "reporting.export-jobs";

    /// <inheritdoc />
    public JobSchedule Schedule => JobSchedule.Every(TimeSpan.FromSeconds(3));

    /// <inheritdoc />
    public async Task ExecuteAsync(CancellationToken cancellationToken) => await processor.ProcessPendingAsync(cancellationToken);
}
