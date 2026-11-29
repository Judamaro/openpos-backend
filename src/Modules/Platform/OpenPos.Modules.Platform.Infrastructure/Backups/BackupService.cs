// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Backups;

/// <summary>
/// The backup engine (SEG-02): consistent dump, assets and manifest into a ZIP, AES-256-GCM encryption with a key that never touches the database,
/// SHA-256 and read-back verification, retention pruning, and the restore procedure. Backups and restores exclude each other with
/// <see cref="BackupLock"/>. Rows of <c>platform.backups</c> are written in short transactions of their own, so a backup that takes minutes never holds a
/// request transaction open.
/// </summary>
/// <param name="dataSource">Source of the lock connection.</param>
/// <param name="dumper">Writes the dump.</param>
/// <param name="restorer">Reloads the tables.</param>
/// <param name="migrations">The migration inventory.</param>
/// <param name="migrationRunner">Applies the migrations after a restore.</param>
/// <param name="maintenance">The maintenance-mode switch.</param>
/// <param name="context">The platform context.</param>
/// <param name="unitOfWork">Short transactions.</param>
/// <param name="events">The event bus.</param>
/// <param name="audit">The audit trail.</param>
/// <param name="businessSettings">The business settings, for the time zone of the retention cuts.</param>
/// <param name="clock">The clock.</param>
/// <param name="backupOptions">The backup options.</param>
/// <param name="assetOptions">The asset store options.</param>
/// <param name="logger">The logger.</param>
internal sealed class BackupService(
    NpgsqlDataSource dataSource,
    DatabaseDumper dumper,
    DatabaseRestorer restorer,
    MigrationInventory migrations,
    MigrationRunner migrationRunner,
    IMaintenanceSwitch maintenance,
    PlatformDbContext context,
    IUnitOfWork unitOfWork,
    IEventBus events,
    IAuditLog audit,
    IBusinessSettingsReader businessSettings,
    IClock clock,
    IOptions<BackupOptions> backupOptions,
    IOptions<AssetStoreOptions> assetOptions,
    ILogger<BackupService> logger) : IBackupService
{
    private static readonly JsonSerializerOptions SnakeJson = new(JsonSerializerDefaults.Web) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    /// <inheritdoc />
    public async Task<Result<Backup>> CreateAsync(BackupKind kind, Guid? requestedBy, CancellationToken cancellationToken)
    {
        var key = BackupOptions.ParseKey(backupOptions.Value.EncryptionKey);
        if (key is null)
        {
            if (kind == BackupKind.Scheduled)
            {
                await RecordConfigurationFailureAsync(kind, cancellationToken);
            }

            return PlatformErrors.BackupNotConfigured();
        }

        await using var held = await BackupLock.TryAcquireAsync(dataSource, cancellationToken);
        return held is null ? PlatformErrors.BackupInProgress() : await RunBackupAsync(kind, requestedBy, key, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<BackupFile>> OpenAsync(Guid backupId, CancellationToken cancellationToken)
    {
        var backup = await context.Backups.AsNoTracking().FirstOrDefaultAsync(row => row.Id == backupId, cancellationToken);
        if (backup is not { Status: BackupStatus.Completed, FileName: { } fileName })
        {
            return PlatformErrors.BackupNotFound();
        }

        var settings = await GetSettingsAsync(cancellationToken);
        var path = Path.Combine(BackupPaths.DirectoryOf(backup, BackupPaths.Directory(settings, backupOptions.Value)), fileName);
        if (!File.Exists(path))
        {
            return PlatformErrors.BackupNotFound();
        }

        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
        return new BackupFile(stream, fileName, stream.Length);
    }

    /// <inheritdoc />
    public async Task<Result<RestoreResultDto>> RestoreAsync(Guid backupId, Guid? restoredBy, CancellationToken cancellationToken)
    {
        var key = BackupOptions.ParseKey(backupOptions.Value.EncryptionKey);
        if (key is null)
        {
            return PlatformErrors.BackupNotConfigured();
        }

        var backup = await context.Backups.AsNoTracking().FirstOrDefaultAsync(row => row.Id == backupId, cancellationToken);
        if (backup is not { Status: BackupStatus.Completed, FileName: { } fileName })
        {
            return PlatformErrors.BackupNotFound();
        }

        var settings = await GetSettingsAsync(cancellationToken);
        var path = Path.Combine(BackupPaths.DirectoryOf(backup, BackupPaths.Directory(settings, backupOptions.Value)), fileName);
        if (!File.Exists(path))
        {
            return PlatformErrors.BackupNotFound();
        }

        await using var held = await BackupLock.TryAcquireAsync(dataSource, cancellationToken);
        return held is null ? PlatformErrors.BackupInProgress() : await RestoreCoreAsync(path, key, backup, restoredBy, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result<RestoreResultDto>> RestoreFileAsync(string path, string? keyBase64, Guid? restoredBy, CancellationToken cancellationToken)
    {
        var key = BackupOptions.ParseKey(keyBase64 ?? backupOptions.Value.EncryptionKey);
        if (key is null)
        {
            return PlatformErrors.BackupNotConfigured();
        }

        if (!File.Exists(path))
        {
            return PlatformErrors.BackupNotFound();
        }

        await using var held = await BackupLock.TryAcquireAsync(dataSource, cancellationToken);
        return held is null ? PlatformErrors.BackupInProgress() : await RestoreCoreAsync(Path.GetFullPath(path), key, null, restoredBy, cancellationToken);
    }

    private async Task<Result<Backup>> RunBackupAsync(BackupKind kind, Guid? requestedBy, byte[] key, CancellationToken cancellationToken)
    {
        var settings = await GetSettingsAsync(cancellationToken);
        var directory = BackupPaths.Directory(settings, backupOptions.Value);

        var started = clock.UtcNow;
        var backup = Backup.Start(Guid.CreateVersion7(), kind, requestedBy, started);
        context.Backups.Add(backup);
        await context.SaveChangesAsync(cancellationToken);

        var fileName = $"openpos-{started:yyyyMMdd-HHmmss}-{backup.Id:N}.opbak";
        var finalPath = Path.Combine(directory, fileName);
        var zipPath = Path.Combine(directory, $".{backup.Id:N}.zip.tmp");
        var partPath = Path.Combine(directory, $".{fileName}.part");
        try
        {
            Directory.CreateDirectory(directory);
            BackupManifest manifest;
            await using (var zipFile = new FileStream(zipPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 81920, useAsync: true))
            {
                using (var zip = new ZipArchive(zipFile, ZipArchiveMode.Create, leaveOpen: true))
                {
                    manifest = await dumper.WriteAsync(zip, Path.GetFullPath(assetOptions.Value.Path), cancellationToken);
                }

                zipFile.Position = 0;
                await using var encrypted = new FileStream(partPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
                await ChunkedAesGcm.EncryptAsync(zipFile, encrypted, key, null, cancellationToken);
            }

            RestrictToOwner(partPath);
            File.Move(partPath, finalPath);
            var checksum = await BackupHashes.Sha256FileAsync(finalPath, cancellationToken);

            // Verification (SEG-02 RN-4): the file is decrypted again and its manifest read back.
            await using (var verified = await OpenedBackup.OpenAsync(finalPath, key, directory, cancellationToken))
            {
                if (verified.Manifest.Tables.Count != manifest.Tables.Count || verified.Manifest.CreatedAt != manifest.CreatedAt)
                {
                    throw new InvalidDataException("The manifest read back from the file differs from the one that was written.");
                }
            }

            var size = new FileInfo(finalPath).Length;
            backup.Complete(fileName, size, checksum, manifest.CoreVersion, manifest.SchemaVersionJson(), BackupPaths.DestinationsJson(directory), clock.UtcNow);
            await InTransactionAsync(
                async () =>
                {
                    await context.SaveChangesAsync(cancellationToken);
                    await events.PublishAsync(new BackupCompleted(backup.Id, BackupWire.Of(kind), size, checksum, manifest.CoreVersion), null, cancellationToken);
                    await audit.RecordAsync(
                        new AuditEntry("system.backup.completed", "backup", backup.Id.ToString(), After: new { kind = BackupWire.Of(kind), size_bytes = size, checksum, file = fileName }),
                        cancellationToken);
                },
                cancellationToken);

            await PruneAsync(settings, cancellationToken);
            return backup;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Backup {BackupId} failed", backup.Id);
            DeleteQuietly(finalPath);
            await FailAsync(backup, exception.Message, CancellationToken.None);
            return Error.From(ErrorCodes.InternalError, detail: "The backup failed: " + exception.Message);
        }
        finally
        {
            DeleteQuietly(zipPath);
            DeleteQuietly(partPath);
        }
    }

    private async Task RecordConfigurationFailureAsync(BackupKind kind, CancellationToken cancellationToken)
    {
        var backup = Backup.Start(Guid.CreateVersion7(), kind, null, clock.UtcNow);
        context.Backups.Add(backup);
        await context.SaveChangesAsync(cancellationToken);
        await FailAsync(backup, "Backups:EncryptionKey is not configured", cancellationToken);
    }

    private async Task FailAsync(Backup backup, string message, CancellationToken cancellationToken)
    {
        backup.Fail(message, clock.UtcNow);
        await InTransactionAsync(
            async () =>
            {
                await context.SaveChangesAsync(cancellationToken);
                await events.PublishAsync(new BackupFailed(backup.Id, BackupWire.Of(backup.Kind), backup.Error ?? message), null, cancellationToken);
                await audit.RecordAsync(new AuditEntry("system.backup.failed", "backup", backup.Id.ToString(), After: new { kind = BackupWire.Of(backup.Kind), error = backup.Error }), cancellationToken);
            },
            cancellationToken);
    }

    private async Task PruneAsync(BackupSettings settings, CancellationToken cancellationToken)
    {
        try
        {
            var completed = await context.Backups
                .Where(backup => backup.Status == BackupStatus.Completed && backup.FinishedAt != null)
                .Select(backup => new { backup.Kind, Candidate = new RetentionCandidate(backup.Id, backup.FinishedAt!.Value) })
                .ToListAsync(cancellationToken);
            var timeZone = await BusinessTimeZoneAsync(cancellationToken);
            var scheduled = completed.Where(row => row.Kind == BackupKind.Scheduled).Select(row => row.Candidate);
            var onDemand = completed.Where(row => row.Kind != BackupKind.Scheduled).Select(row => row.Candidate);
            List<Guid> toPrune =
            [
                .. BackupRetention.SelectToPrune(scheduled, settings.RetentionDaily, settings.RetentionWeekly, settings.RetentionMonthly, timeZone),
                .. BackupRetention.SelectExpiredOnDemand(onDemand, clock.UtcNow),
            ];
            if (toPrune.Count == 0)
            {
                return;
            }

            var fallback = BackupPaths.Directory(settings, backupOptions.Value);
            var rows = await context.Backups.Where(backup => toPrune.Contains(backup.Id)).ToListAsync(cancellationToken);
            foreach (var row in rows)
            {
                if (row.FileName is { } file)
                {
                    DeleteQuietly(Path.Combine(BackupPaths.DirectoryOf(row, fallback), file));
                }

                row.Prune();
            }

            await InTransactionAsync(
                async () =>
                {
                    await context.SaveChangesAsync(cancellationToken);
                    await audit.RecordAsync(new AuditEntry("system.backup.pruned", "backup", After: new { backup_ids = toPrune, retention = new { daily = settings.RetentionDaily, weekly = settings.RetentionWeekly, monthly = settings.RetentionMonthly } }), cancellationToken);
                },
                cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Pruning old backups failed; the new backup is unaffected");
        }
    }

    private async Task<Result<RestoreResultDto>> RestoreCoreAsync(string path, byte[] key, Backup? registered, Guid? restoredBy, CancellationToken cancellationToken)
    {
        var known = migrations.Known();
        if (registered?.SchemaVersion is { } registeredVersion
            && JsonSerializer.Deserialize<Dictionary<string, List<string>>>(registeredVersion, SnakeJson) is { } registeredMigrations)
        {
            var ahead = BackupManifest.SchemasAhead(registeredMigrations.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<string>)pair.Value), known);
            if (ahead.Count > 0)
            {
                return PlatformErrors.BackupNewerThanCore(ahead);
            }
        }

        if (registered?.Checksum is { } expected && !string.Equals(await BackupHashes.Sha256FileAsync(path, cancellationToken), expected, StringComparison.Ordinal))
        {
            return PlatformErrors.ChecksumMismatch();
        }

        OpenedBackup opened;
        try
        {
            opened = await OpenedBackup.OpenAsync(path, key, Path.GetDirectoryName(path)!, cancellationToken);
        }
        catch (CryptographicException)
        {
            return PlatformErrors.DecryptionFailed();
        }
        catch (InvalidDataException exception)
        {
            return PlatformErrors.BackupIncompatible(exception.Message);
        }

        await using (opened)
        {
            var manifestAhead = BackupManifest.SchemasAhead(opened.Manifest.SchemaVersion, known);
            if (manifestAhead.Count > 0)
            {
                return PlatformErrors.BackupNewerThanCore(manifestAhead);
            }

            if (await restorer.CheckCompatibilityAsync(opened.Manifest, cancellationToken) is { } mismatch)
            {
                return PlatformErrors.BackupIncompatible(mismatch);
            }

            // The state that is about to be replaced is backed up first (SEG-02 RN-5), with the active key.
            var activeKey = BackupOptions.ParseKey(backupOptions.Value.EncryptionKey) ?? key;
            var preRestore = await RunBackupAsync(BackupKind.PreRestore, restoredBy, activeKey, cancellationToken);
            if (preRestore.IsFailure)
            {
                return preRestore.Error;
            }

            var older = BackupManifest.IsOlder(opened.Manifest.SchemaVersion, known);
            int tables;
            long rows;
            int assetFiles;
            await maintenance.SetAsync(true, cancellationToken);
            try
            {
                assetFiles = await RestoreAssetsAsync(opened, cancellationToken);
                (tables, rows) = await restorer.RestoreTablesAsync(opened.Zip, opened.Manifest, cancellationToken);
                await migrationRunner.MigrateAsync(cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Restore of {File} failed; the database was left as it was", path);
                return Error.From(ErrorCodes.InternalError, detail: "The restore failed and the database was not changed: " + exception.Message);
            }
            finally
            {
                await maintenance.SetAsync(false, CancellationToken.None);
            }

            var fileName = Path.GetFileName(path);
            await InTransactionAsync(
                async () =>
                {
                    await audit.RecordAsync(
                        new AuditEntry(
                            "system.restore.completed",
                            "backup",
                            registered?.Id.ToString() ?? fileName,
                            After: new { backup_file = fileName, backup_created_at = opened.Manifest.CreatedAt, pre_restore_backup_id = preRestore.Value.Id, tables, rows, migrations_applied = older }),
                        cancellationToken);
                    await events.PublishAsync(new SystemRestored(fileName, opened.Manifest.CreatedAt, preRestore.Value.Id, restoredBy, older), null, cancellationToken);
                },
                cancellationToken);

            return new RestoreResultDto(fileName, opened.Manifest.CreatedAt, preRestore.Value.Id, older, tables, rows, assetFiles, clock.UtcNow);
        }
    }

    private async Task<int> RestoreAssetsAsync(OpenedBackup opened, CancellationToken cancellationToken)
    {
        var root = Path.GetFullPath(assetOptions.Value.Path);
        var written = 0;
        foreach (var asset in opened.Manifest.Assets)
        {
            var full = Path.GetFullPath(Path.Combine(root, asset.Path));
            if (!full.StartsWith(root, StringComparison.Ordinal))
            {
                throw new InvalidDataException($"The asset path {asset.Path} escapes the asset store.");
            }

            var entry = opened.Zip.GetEntry("assets/" + asset.Path) ?? throw new InvalidDataException($"The backup has no asset {asset.Path}.");
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            var temporary = full + ".restoring";
            await using (var source = entry.Open())
            await using (var target = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                await source.CopyToAsync(target, cancellationToken);
            }

            if (!string.Equals(await BackupHashes.Sha256FileAsync(temporary, cancellationToken), asset.Sha256, StringComparison.Ordinal))
            {
                File.Delete(temporary);
                throw new InvalidDataException($"The asset {asset.Path} does not match its checksum.");
            }

            File.Move(temporary, full, overwrite: true);
            written++;
        }

        return written;
    }

    /// <summary>
    /// Runs a unit of work in a short transaction of the shared session, then detaches the context from it: the context keeps the transaction it was enlisted
    /// in, which would make every later query of this scope fail with "Transaction is already completed".
    /// </summary>
    private async Task InTransactionAsync(Func<Task> work, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);
            await work();
            await scope.CommitAsync(cancellationToken);
        }
        finally
        {
            await context.Database.UseTransactionAsync(null, CancellationToken.None);
        }
    }

    private Task<BackupSettings> GetSettingsAsync(CancellationToken cancellationToken) => new BackupRepository(context, clock).GetSettingsAsync(cancellationToken);

    private async Task<TimeZoneInfo> BusinessTimeZoneAsync(CancellationToken cancellationToken)
    {
        var settings = await businessSettings.GetAsync(cancellationToken);
        try
        {
            return settings is null ? TimeZoneInfo.Utc : TimeZoneInfo.FindSystemTimeZoneById(settings.Timezone);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.Utc;
        }
    }

    private static void RestrictToOwner(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    private static void DeleteQuietly(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Best effort: a leftover temporary file is harmless.
        }
        catch (UnauthorizedAccessException)
        {
            // Best effort.
        }
    }
}
