// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Backups;

/// <summary>Handlers of the backup endpoints (SEG-02): list, create, download, restore and settings. Each state change is audited.</summary>
/// <param name="repository">The backup repository.</param>
/// <param name="service">The backup service.</param>
/// <param name="passwords">Re-checks the password of the administrator.</param>
/// <param name="actor">The caller.</param>
/// <param name="audit">The audit trail.</param>
/// <param name="clock">The clock.</param>
internal sealed class BackupHandlers(
    IBackupRepository repository,
    IBackupService service,
    IPasswordConfirmation passwords,
    ICurrentActor actor,
    IAuditLog audit,
    IClock clock) :
    IQueryHandler<ListBackupsQuery, CursorPage<BackupDto>>,
    ICommandHandler<CreateBackupCommand, BackupDto>,
    IQueryHandler<DownloadBackupQuery, BackupFile>,
    ICommandHandler<RestoreBackupCommand, RestoreResultDto>,
    IQueryHandler<GetBackupSettingsQuery, BackupSettingsDto>,
    ICommandHandler<UpdateBackupSettingsCommand, BackupSettingsDto>
{
    /// <inheritdoc />
    public async Task<Result<CursorPage<BackupDto>>> Handle(ListBackupsQuery query, CancellationToken cancellationToken)
    {
        Result<CursorPage<Backup>> page = await repository.ListAsync(query.Sort, query.Cursor, PageLimits.Normalize(query.Limit), cancellationToken);
        return page.IsFailure ? page.Error : new CursorPage<BackupDto>([.. page.Value.Data.Select(BackupDto.From)], page.Value.NextCursor);
    }

    /// <inheritdoc />
    public async Task<Result<BackupDto>> Handle(CreateBackupCommand command, CancellationToken cancellationToken)
    {
        var result = await service.CreateAsync(BackupKind.Manual, actor.UserId, cancellationToken);
        return result.IsFailure ? result.Error : BackupDto.From(result.Value);
    }

    /// <inheritdoc />
    public async Task<Result<BackupFile>> Handle(DownloadBackupQuery query, CancellationToken cancellationToken)
    {
        var result = await service.OpenAsync(query.BackupId, cancellationToken);
        if (result.IsFailure)
        {
            return result.Error;
        }

        await audit.RecordAsync(new AuditEntry("system.backup.downloaded", "backup", query.BackupId.ToString()), cancellationToken);
        return result.Value;
    }

    /// <inheritdoc />
    public async Task<Result<RestoreResultDto>> Handle(RestoreBackupCommand command, CancellationToken cancellationToken)
    {
        if (!string.Equals(command.Confirmation, RestoreBackupCommand.ConfirmationPhrase, StringComparison.Ordinal))
        {
            return PlatformErrors.ConfirmationRequired();
        }

        if (actor.UserId is not { } userId || !await passwords.VerifyAsync(userId, command.Password, cancellationToken))
        {
            await audit.RecordAsync(new AuditEntry("system.backup.restore_denied", "backup", command.BackupId.ToString(), After: new { reason = "invalid_password" }), cancellationToken);
            return PlatformErrors.InvalidPassword();
        }

        return await service.RestoreAsync(command.BackupId, userId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<BackupSettingsDto>> Handle(GetBackupSettingsQuery query, CancellationToken cancellationToken) =>
        BackupSettingsDto.From(await repository.GetSettingsAsync(cancellationToken));

    /// <inheritdoc />
    public async Task<Result<BackupSettingsDto>> Handle(UpdateBackupSettingsCommand command, CancellationToken cancellationToken)
    {
        var settings = await repository.GetSettingsAsync(cancellationToken);
        var version = settings.EnsureVersion(command.ExpectedVersion);
        if (version.IsFailure)
        {
            return version.Error;
        }

        var before = BackupSettingsDto.From(settings);
        settings.Update(
            command.ScheduleHour ?? settings.ScheduleHour,
            command.RetentionDaily ?? settings.RetentionDaily,
            command.RetentionWeekly ?? settings.RetentionWeekly,
            command.RetentionMonthly ?? settings.RetentionMonthly,
            command.DestinationPath is null ? settings.DestinationPath : command.DestinationPath,
            command.TestRestoreEnabled ?? settings.TestRestoreEnabled,
            actor.UserId,
            clock.UtcNow);
        await repository.SaveSettingsAsync(cancellationToken);
        var after = BackupSettingsDto.From(settings) with { Version = command.ExpectedVersion + 1 };
        await audit.RecordAsync(new AuditEntry("system.backup_settings.updated", "backup_settings", "1", Before: before, After: after), cancellationToken);
        return after;
    }

    private sealed record BackupCursor(DateTimeOffset StartedAt, Guid Id);
}
