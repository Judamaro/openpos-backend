// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Domain;

/// <summary>Singleton row of the backup configuration (SEG-02 RN-1 and RN-3).</summary>
public sealed class BackupSettings : IVersioned
{
    /// <summary>Identifier of the only row.</summary>
    public const int SingletonId = 1;

    /// <summary>Default hour of the daily backup in business time.</summary>
    public const int DefaultScheduleHour = 3;

    /// <summary>Default number of daily backups kept.</summary>
    public const int DefaultRetentionDaily = 7;

    /// <summary>Default number of weekly backups kept.</summary>
    public const int DefaultRetentionWeekly = 4;

    /// <summary>Default number of monthly backups kept.</summary>
    public const int DefaultRetentionMonthly = 12;

    /// <summary>Required by Entity Framework Core.</summary>
    private BackupSettings()
    {
    }

    /// <summary>Gets the identifier (always <see cref="SingletonId"/>).</summary>
    public int Id { get; private set; } = SingletonId;

    /// <summary>Gets the optimistic-concurrency version (incremented by the persistence layer on every update).</summary>
    public int Version { get; private set; }

    /// <summary>Gets the hour (0 to 23) of the daily backup in business time.</summary>
    public int ScheduleHour { get; private set; } = DefaultScheduleHour;

    /// <summary>Gets how many daily backups are kept.</summary>
    public int RetentionDaily { get; private set; } = DefaultRetentionDaily;

    /// <summary>Gets how many weekly backups are kept.</summary>
    public int RetentionWeekly { get; private set; } = DefaultRetentionWeekly;

    /// <summary>Gets how many monthly backups are kept.</summary>
    public int RetentionMonthly { get; private set; } = DefaultRetentionMonthly;

    /// <summary>Gets the destination folder, or null to use <c>Backups:Path</c>.</summary>
    public string? DestinationPath { get; private set; }

    /// <summary>Gets a value indicating whether every scheduled backup is also restored into a scratch schema to prove it (reserved for a later phase).</summary>
    public bool TestRestoreEnabled { get; private set; }

    /// <summary>Gets when the settings were last changed.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Gets the user that last changed the settings.</summary>
    public Guid? UpdatedBy { get; private set; }

    /// <summary>Creates the default settings.</summary>
    /// <param name="now">The current instant.</param>
    /// <returns>The settings.</returns>
    public static BackupSettings CreateDefault(DateTimeOffset now) => new() { UpdatedAt = now };

    /// <summary>Replaces the configuration.</summary>
    /// <param name="scheduleHour">Hour of the daily backup.</param>
    /// <param name="retentionDaily">Daily backups kept.</param>
    /// <param name="retentionWeekly">Weekly backups kept.</param>
    /// <param name="retentionMonthly">Monthly backups kept.</param>
    /// <param name="destinationPath">Destination folder, or null.</param>
    /// <param name="testRestoreEnabled">The test-restore flag.</param>
    /// <param name="updatedBy">The user making the change.</param>
    /// <param name="now">The current instant.</param>
    public void Update(int scheduleHour, int retentionDaily, int retentionWeekly, int retentionMonthly, string? destinationPath, bool testRestoreEnabled, Guid? updatedBy, DateTimeOffset now)
    {
        ScheduleHour = scheduleHour;
        RetentionDaily = retentionDaily;
        RetentionWeekly = retentionWeekly;
        RetentionMonthly = retentionMonthly;
        DestinationPath = string.IsNullOrWhiteSpace(destinationPath) ? null : destinationPath.Trim();
        TestRestoreEnabled = testRestoreEnabled;
        UpdatedBy = updatedBy;
        UpdatedAt = now;
    }
}
