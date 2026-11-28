// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Infrastructure.Jobs;

/// <summary>Daily verification of <c>customer_stats</c> (recomputes from Sales, logs the drift and repairs it). 04:30 UTC.</summary>
/// <param name="verifier">The verifier.</param>
internal sealed class CustomerStatsVerificationJob(CustomerStatsVerifier verifier) : IScheduledJob
{
    /// <inheritdoc />
    public string Name => "customers.stats-verification";

    /// <inheritdoc />
    public JobSchedule Schedule => JobSchedule.Cron("30 4 * * *");

    /// <inheritdoc />
    public async Task ExecuteAsync(CancellationToken cancellationToken) => await verifier.VerifyAsync(repair: true, cancellationToken);
}
