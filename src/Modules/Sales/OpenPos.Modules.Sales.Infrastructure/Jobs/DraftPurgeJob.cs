// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Jobs;

/// <summary>POS-01 RN-7 and POS-02 RN-5: every 15 minutes, DRAFT and PARKED sales without activity for 24 hours are discarded (with lines) or deleted (without).</summary>
/// <param name="dispatcher">The dispatcher.</param>
/// <param name="logger">The logger.</param>
internal sealed class DraftPurgeJob(IDispatcher dispatcher, ILogger<DraftPurgeJob> logger) : IScheduledJob
{
    private const int BatchSize = 200;

    public string Name => "sales.draft-purge";

    public JobSchedule Schedule => JobSchedule.Every(TimeSpan.FromMinutes(15));

    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        int discarded = 0, deleted = 0;
        PurgeResult batch;
        do
        {
            var result = await dispatcher.Send(new PurgeStaleDraftsCommand(BatchSize), cancellationToken);
            if (result.IsFailure)
            {
                logger.LogError("Draft purge failed: {Code} {Detail}", result.Error.Code, result.Error.Detail);
                return;
            }

            batch = result.Value;
            discarded += batch.Discarded;
            deleted += batch.Deleted;
        }
        while (batch.Total >= BatchSize);

        if (discarded + deleted > 0)
        {
            logger.LogInformation("Purged stale drafts: {Discarded} discarded, {Deleted} deleted", discarded, deleted);
        }
    }
}
