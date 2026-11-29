// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Jobs;

/// <summary>
/// The daily backup (SEG-02 RN-1). It wakes up every ten minutes and takes the backup once the configured hour of the business day has passed and no
/// scheduled backup was started since then, so a worker that was down at 03:00 catches up. A failed attempt is retried up to three times a day; every
/// failure publishes <c>backup.failed</c>. Retention pruning runs after each successful backup.
/// </summary>
/// <param name="service">The backup service.</param>
/// <param name="repository">The settings.</param>
/// <param name="context">The platform context.</param>
/// <param name="businessSettings">The business settings (time zone).</param>
/// <param name="clock">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed class ScheduledBackupJob(
    IBackupService service,
    IBackupRepository repository,
    PlatformDbContext context,
    IBusinessSettingsReader businessSettings,
    IClock clock,
    ILogger<ScheduledBackupJob> logger) : IScheduledJob
{
    private const int MaxFailuresPerDay = 3;

    /// <inheritdoc />
    public string Name => "platform.scheduled-backup";

    /// <inheritdoc />
    public JobSchedule Schedule => JobSchedule.Every(TimeSpan.FromMinutes(10));

    /// <inheritdoc />
    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        var settings = await repository.GetSettingsAsync(cancellationToken);
        var timeZone = await TimeZoneAsync(cancellationToken);
        var now = clock.UtcNow;
        var local = TimeZoneInfo.ConvertTime(now, timeZone);
        var scheduledLocal = new DateTime(local.Year, local.Month, local.Day, settings.ScheduleHour, 0, 0, DateTimeKind.Unspecified);
        var scheduledUtc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(timeZone.IsInvalidTime(scheduledLocal) ? scheduledLocal.AddHours(1) : scheduledLocal, timeZone), TimeSpan.Zero);
        if (now < scheduledUtc)
        {
            return;
        }

        var today = await context.Backups
            .Where(backup => backup.Kind == BackupKind.Scheduled && backup.StartedAt >= scheduledUtc)
            .Select(backup => backup.Status)
            .ToListAsync(cancellationToken);
        if (today.Any(status => status != BackupStatus.Failed) || today.Count >= MaxFailuresPerDay)
        {
            return;
        }

        var result = await service.CreateAsync(BackupKind.Scheduled, null, cancellationToken);
        if (result.IsFailure)
        {
            logger.LogError("Scheduled backup failed: {Code} {Detail}", result.Error.Code, result.Error.Detail);
        }
    }

    private async Task<TimeZoneInfo> TimeZoneAsync(CancellationToken cancellationToken)
    {
        var business = await businessSettings.GetAsync(cancellationToken);
        try
        {
            return business is null ? TimeZoneInfo.Utc : TimeZoneInfo.FindSystemTimeZoneById(business.Timezone);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.Utc;
        }
    }
}
