// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Backups;

/// <summary>The backup configuration (SEG-02 RN-1 and RN-3).</summary>
/// <param name="ScheduleHour">Hour (0 to 23) of the daily backup in business time.</param>
/// <param name="RetentionDaily">Daily backups kept.</param>
/// <param name="RetentionWeekly">Weekly backups kept.</param>
/// <param name="RetentionMonthly">Monthly backups kept.</param>
/// <param name="DestinationPath">Destination folder; null means the configured default.</param>
/// <param name="TestRestoreEnabled">The test-restore flag.</param>
/// <param name="UpdatedAt">When the settings changed last.</param>
/// <param name="Version">Optimistic-concurrency version (the <c>ETag</c>).</param>
public sealed record BackupSettingsDto(int ScheduleHour, int RetentionDaily, int RetentionWeekly, int RetentionMonthly, string? DestinationPath, bool TestRestoreEnabled, DateTimeOffset UpdatedAt, int Version) : IVersioned
{
    /// <summary>Maps the settings.</summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The DTO.</returns>
    public static BackupSettingsDto From(BackupSettings settings) => new(
        settings.ScheduleHour,
        settings.RetentionDaily,
        settings.RetentionWeekly,
        settings.RetentionMonthly,
        settings.DestinationPath,
        settings.TestRestoreEnabled,
        settings.UpdatedAt,
        settings.Version);
}
