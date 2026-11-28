// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Infrastructure.Jobs;

/// <summary>Hourly: expires the exports older than 24 hours and deletes their files.</summary>
/// <param name="processor">The export processor.</param>
internal sealed class ExportExpiryJob(ExportJobProcessor processor) : IScheduledJob
{
    /// <inheritdoc />
    public string Name => "reporting.export-expiry";

    /// <inheritdoc />
    public JobSchedule Schedule => JobSchedule.Every(TimeSpan.FromHours(1));

    /// <inheritdoc />
    public async Task ExecuteAsync(CancellationToken cancellationToken) => _ = await processor.ExpireAsync(cancellationToken);
}
