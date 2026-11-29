// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Backups;

/// <summary>PUT /settings/backups: replaces the schedule, the retention, the destination and the test-restore flag. Absent fields keep their value.</summary>
/// <param name="ScheduleHour">Hour (0 to 23) of the daily backup in business time.</param>
/// <param name="RetentionDaily">Daily backups kept.</param>
/// <param name="RetentionWeekly">Weekly backups kept.</param>
/// <param name="RetentionMonthly">Monthly backups kept.</param>
/// <param name="DestinationPath">Destination folder; an empty string restores the default.</param>
/// <param name="TestRestoreEnabled">The test-restore flag.</param>
/// <param name="ExpectedVersion">The settings version the client last saw (<c>If-Match</c>); filled in by the endpoint, never read from the body.</param>
[Audited(PermissionCodes.SystemBackupsManage)]
public sealed record UpdateBackupSettingsCommand(
    int? ScheduleHour,
    int? RetentionDaily,
    int? RetentionWeekly,
    int? RetentionMonthly,
    string? DestinationPath,
    bool? TestRestoreEnabled,
    int ExpectedVersion = 0) : ICommand<BackupSettingsDto>;
