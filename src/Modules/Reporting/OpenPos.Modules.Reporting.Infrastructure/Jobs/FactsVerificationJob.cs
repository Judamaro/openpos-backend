// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Infrastructure.Jobs;

/// <summary>
/// Nightly rebuild and verification of the daily facts (section 10 of the spec): recomputes the last days from Sales, compares them with what the
/// consumers stored and repairs any difference. 07:30 UTC (02:30 in Bogota).
/// </summary>
/// <param name="rebuilder">The rebuilder.</param>
/// <param name="settings">The business settings.</param>
/// <param name="unitOfWork">The unit of work.</param>
/// <param name="clock">The clock.</param>
/// <param name="options">The module options.</param>
/// <param name="logger">The logger.</param>
internal sealed class FactsVerificationJob(
    FactsRebuilder rebuilder,
    IBusinessSettingsReader settings,
    IUnitOfWork unitOfWork,
    IClock clock,
    IOptions<ReportingOptions> options,
    ILogger<FactsVerificationJob> logger) : IScheduledJob
{
    /// <inheritdoc />
    public string Name => "reporting.facts-verification";

    /// <inheritdoc />
    public JobSchedule Schedule => JobSchedule.Cron("30 7 * * *");

    /// <inheritdoc />
    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        var business = await settings.GetAsync(cancellationToken);
        if (business is null)
        {
            return;
        }

        var today = BusinessCalendar.For(business.Timezone).DayOf(clock.UtcNow);

        await using var transaction = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);
        var result = await rebuilder.VerifyAsync(today.AddDays(-Math.Max(1, options.Value.VerificationDays)), today, repair: true, cancellationToken);
        if (result.IsSuccess)
        {
            logger.LogInformation(
                "Facts verified {From}..{To}: {Sales} sales, {Rows} rows, {Mismatches} mismatches, repaired {Repaired}",
                result.Value.From,
                result.Value.To,
                result.Value.SalesChecked,
                result.Value.RowsChecked,
                result.Value.Mismatches,
                result.Value.Repaired);
        }

        await transaction.CommitAsync(cancellationToken);
    }
}
