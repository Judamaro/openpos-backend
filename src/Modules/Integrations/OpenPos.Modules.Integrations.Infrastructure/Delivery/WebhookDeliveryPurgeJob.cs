// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Delivery;

/// <summary>Deletes the finished deliveries (and, by cascade, their attempts) older than 30 days (API-02 RN-11).</summary>
/// <param name="session">The database session used to delete the rows.</param>
/// <param name="clock">The clock.</param>
/// <param name="logger">The logger that reports the purge.</param>
internal sealed class WebhookDeliveryPurgeJob(IDbSession session, IClock clock, ILogger<WebhookDeliveryPurgeJob> logger) : IScheduledJob
{
    /// <inheritdoc />
    public string Name => "integrations.webhook-deliveries-purge";

    /// <inheritdoc />
    public JobSchedule Schedule => JobSchedule.Cron("23 3 * * *");

    /// <inheritdoc />
    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        var deleted = await session.ExecuteAsync(
            "DELETE FROM integrations.webhook_deliveries WHERE status IN ('SUCCEEDED', 'DEAD', 'CANCELLED') AND completed_at < @cutoff",
            new { cutoff = clock.UtcNow.AddDays(-WebhookLimits.RetentionDays).UtcDateTime },
            cancellationToken);
        if (deleted > 0)
        {
            logger.LogInformation("Purged {Count} finished webhook delivery(ies) older than {Days} days", deleted, WebhookLimits.RetentionDays);
        }
    }
}
