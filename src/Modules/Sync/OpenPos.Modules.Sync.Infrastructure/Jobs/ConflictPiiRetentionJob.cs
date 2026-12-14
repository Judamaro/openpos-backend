// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Jobs;

/// <summary>Daily, 05:10 UTC: redacts the personal data of the resolved <c>CUSTOMER_DUPLICATE</c> conflicts resolved more than <c>conflict_pii_retention_days</c> ago (ADR 0017 section 13). Open conflicts are never touched.</summary>
/// <param name="settings">The settings store.</param>
/// <param name="redactor">The redactor.</param>
/// <param name="clock">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed class ConflictPiiRetentionJob(ISyncSettingsStore settings, ConflictPiiRedactor redactor, IClock clock, ILogger<ConflictPiiRetentionJob> logger) : IScheduledJob
{
    /// <inheritdoc />
    public string Name => "sync.conflict-pii-retention";

    /// <inheritdoc />
    public JobSchedule Schedule => JobSchedule.Cron("10 5 * * *");

    /// <inheritdoc />
    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        var days = (await settings.GetAsync(cancellationToken)).Settings.ConflictPiiRetentionDays;
        var now = clock.UtcNow;
        var cutoff = now.AddDays(-days);
        var total = 0;
        int batch;
        do
        {
            batch = await redactor.RedactResolvedBeforeAsync(cutoff, SyncLimits.PiiRedactionBatchSize, now, cancellationToken);
            total += batch;
        }
        while (batch >= SyncLimits.PiiRedactionBatchSize);

        if (total > 0)
        {
            logger.LogInformation("Redacted the personal data of {Count} resolved conflict(s) older than {Days} days", total, days);
        }
    }
}
