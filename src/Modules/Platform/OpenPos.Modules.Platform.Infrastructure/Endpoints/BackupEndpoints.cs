// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Endpoints;

/// <summary>Minimal API endpoints of backups and restores (SEG-02). All of them need the sensitive permission <c>system.backups.manage</c> and are audited.</summary>
internal static class BackupEndpoints
{
    /// <summary>Maps the backup endpoints and the backup settings.</summary>
    /// <param name="endpoints">The route builder.</param>
    public static void MapBackupEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var backups = endpoints.MapGroup("/backups").WithTags("Backups");

        backups.MapGet(string.Empty, async ([FromQuery(Name = "cursor")] string? cursor, [FromQuery(Name = "limit")] int? limit, [FromQuery(Name = "sort")] string? sort, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.Query(new ListBackupsQuery(cursor, limit, sort), cancellationToken)).ToHttpResult())
            .WithSummary("Backups newest first (the pruned ones are not listed)")
            .WithSort(BackupRepository.Sort.Description)
            .RequirePermission(PermissionCodes.SystemBackupsManage);

        backups.MapPost(string.Empty, async (IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.Send(new CreateBackupCommand(), cancellationToken)).ToCreatedResult(backup => $"/api/v1/backups/{backup.Id}"))
            .WithSummary("Takes a backup now (consistent dump, assets, AES-256-GCM, verified); 409 BACKUP_IN_PROGRESS while another backup or restore runs; 409 BACKUP_NOT_CONFIGURED without Backups:EncryptionKey")
            .WithErrorCodes(ErrorCodes.BackupInProgress, ErrorCodes.BackupNotConfigured)
            .RequirePermission(PermissionCodes.SystemBackupsManage);

        backups.MapGet("/{backupId:guid}/download", async (Guid backupId, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.Query(new DownloadBackupQuery(backupId), cancellationToken))
                    .ToHttpResult(file => Results.File(file.Content, "application/octet-stream", file.FileName)))
            .WithSummary("Downloads the encrypted file of a completed backup")
            .WithErrorCodes(ErrorCodes.NotFound)
            .RequirePermission(PermissionCodes.SystemBackupsManage);

        backups.MapPost("/{backupId:guid}/restore", async (
                    Guid backupId,
                    RestoreBackupBody body,
                    IDispatcher dispatcher,
                    IOptions<BackupOptions> options,
                    IHostApplicationLifetime lifetime,
                    CancellationToken cancellationToken) =>
            {
                var result = await dispatcher.Send(new RestoreBackupCommand(backupId, body.Password, body.Confirmation), cancellationToken);
                if (result.IsSuccess && options.Value.RestartAfterRestore)
                {
                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(TimeSpan.FromSeconds(2), CancellationToken.None);
                        lifetime.StopApplication();
                    });
                }

                return result.ToHttpResult();
            })
            .WithSummary("Restores a backup: needs the current password of the administrator and the confirmation phrase RESTAURAR; takes a pre-restore backup, enters maintenance mode (503 for everything but /health), reloads every table, runs the migrations")
            .WithErrorCodes(
                ErrorCodes.BackupInProgress,
                ErrorCodes.BackupNewerThanCore,
                ErrorCodes.BackupChecksumMismatch,
                ErrorCodes.DecryptionFailed,
                ErrorCodes.BackupIncompatible,
                ErrorCodes.BackupNotConfigured,
                ErrorCodes.InvalidCredentials,
                ErrorCodes.NotFound)
            .RequirePermission(PermissionCodes.SystemBackupsManage);

        var settings = endpoints.MapGroup("/settings/backups").WithTags("Backups");
        settings.MapGet(string.Empty, async (IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.Query(new GetBackupSettingsQuery(), cancellationToken)).ToHttpResult())
            .WithSummary("Backup schedule, retention, destination and test-restore flag")
            .RequirePermission(PermissionCodes.SystemBackupsManage);

        settings.MapPut(string.Empty, async (UpdateBackupSettingsCommand command, ExpectedVersion version, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                (await dispatcher.Send(command with { ExpectedVersion = version.Value }, cancellationToken)).ToHttpResult())
            .WithSummary("Sets the hour of the daily backup in business time (default 03:00), the retention (7 daily, 4 weekly, 12 monthly), the destination folder and the test-restore flag; requires If-Match")
            .RequirePermission(PermissionCodes.SystemBackupsManage)
            .WithIfMatch();
    }
}
