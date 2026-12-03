// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Import;

/// <summary>
/// <c>pos import-full</c> (OSS-05): loads an export-all bundle (plain ZIP or the password-encrypted envelope) into a fresh installation. Nothing is written
/// before the bundle is validated (<see cref="ExportBundleValidator"/>) and the target is known to be fresh (<see cref="FreshInstallCheck"/>). The load is one
/// transaction on the owner connection, like a restore: <c>TRUNCATE</c> of the entities of the bundle (reference data seeded by the migrations is reloaded from
/// the bundle too), <c>COPY ... FROM STDIN (FORMAT csv, HEADER true)</c> in dependency order, sequences moved past the loaded values; maintenance mode is on
/// meanwhile. The export carries no secrets, so imported users get a placeholder that no hash verifies (<see cref="ImportedCredentials"/>) and must have their
/// password reset; API keys are not imported; the audit chain is not imported either (its hashes are not exported): the live chain gets one new entry,
/// <c>system.data.imported</c>, so it keeps verifying. Finally the administrator of the command is created (or taken over) and the setup is marked completed.
/// </summary>
/// <param name="dataSource">Source of the lock connection.</param>
/// <param name="settings">Connection strings; the load uses the one with DDL rights.</param>
/// <param name="validator">Validates the bundle.</param>
/// <param name="maintenance">The maintenance-mode switch.</param>
/// <param name="identity">Creates the administrator.</param>
/// <param name="unitOfWork">Short transactions.</param>
/// <param name="audit">The audit trail.</param>
/// <param name="events">The event bus.</param>
/// <param name="systemState">The system state, to mark the setup completed.</param>
/// <param name="assetOptions">The asset store options.</param>
/// <param name="logger">The logger.</param>
internal sealed class FullImportService(
    NpgsqlDataSource dataSource,
    DatabaseSettings settings,
    ExportBundleValidator validator,
    IMaintenanceSwitch maintenance,
    IIdentityProvisioning identity,
    IUnitOfWork unitOfWork,
    IAuditLog audit,
    IEventBus events,
    ISystemStateStore systemState,
    IOptions<AssetStoreOptions> assetOptions,
    ILogger<FullImportService> logger)
{
    /// <summary>Imports a bundle.</summary>
    /// <param name="path">The <c>.zip</c> or <c>.zip.enc</c> file.</param>
    /// <param name="password">The password of an encrypted bundle.</param>
    /// <param name="administratorUsername">The administrator to create or take over.</param>
    /// <param name="administratorPassword">Its password.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>What was loaded, or why the import was refused (nothing is changed then).</returns>
    public async Task<Result<ImportFullSummary>> ImportAsync(string path, string? password, string administratorUsername, string administratorPassword, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            return Error.NotFound("The bundle file does not exist");
        }

        var request = new UpsertAdministratorRequest(administratorUsername, administratorPassword);
        var administrator = await identity.ValidateAdministratorAsync(request, cancellationToken);
        if (administrator.IsFailure)
        {
            return administrator.Error;
        }

        await using var held = await BackupLock.TryAcquireAsync(dataSource, cancellationToken);
        if (held is null)
        {
            return PlatformErrors.BackupInProgress();
        }

        OpenedExport opened;
        try
        {
            opened = await OpenedExport.OpenAsync(path, password, Path.GetDirectoryName(Path.GetFullPath(path))!, cancellationToken);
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
            await using var connection = new NpgsqlConnection(settings.MigrationString);
            await connection.OpenAsync(cancellationToken);
            var reasons = await FreshInstallCheck.FindReasonsAsync(connection, cancellationToken);
            if (reasons.Count > 0)
            {
                return PlatformErrors.ImportTargetNotFresh(reasons);
            }

            var catalog = await DatabaseCatalog.LoadAsync(connection, cancellationToken);
            var planned = await validator.ValidateAsync(opened, catalog, connection, cancellationToken);
            if (planned.IsFailure)
            {
                return planned.Error;
            }

            var plan = planned.Value;
            int assetFiles;
            await maintenance.SetAsync(true, cancellationToken);
            try
            {
                assetFiles = await WriteAssetsAsync(opened, plan, cancellationToken);
                await LoadAsync(connection, catalog, opened, plan, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogError(exception, "Import of {File} failed; the database was left as it was", path);
                return Error.From(ErrorCodes.InternalError, detail: "The import failed and the database was not changed: " + exception.Message);
            }
            finally
            {
                await maintenance.SetAsync(false, CancellationToken.None);
            }

            return await FinishAsync(opened.Manifest, plan, assetFiles, request, cancellationToken);
        }
    }

    private async Task<Result<ImportFullSummary>> FinishAsync(ExportManifest manifest, ImportPlan plan, int assetFiles, UpsertAdministratorRequest request, CancellationToken cancellationToken)
    {
        await using var scope = await unitOfWork.BeginAsync(cancellationToken: cancellationToken);
        var provisioned = await identity.UpsertAdministratorAsync(request, cancellationToken);
        if (provisioned.IsFailure)
        {
            return provisioned.Error;
        }

        await audit.RecordAsync(
            new AuditEntry(
                "system.data.imported",
                "system",
                After: new
                {
                    source_core_version = manifest.CoreVersion,
                    source_generated_at = manifest.GeneratedAt,
                    tables = plan.Tables.Count,
                    rows = plan.Rows,
                    asset_files = assetFiles,
                    counts = manifest.Counts,
                    administrator = provisioned.Value.Username,
                },
                ActorId: provisioned.Value.UserId),
            cancellationToken);
        await systemState.SetAsync(SystemStateKeys.SetupCompleted, "true", cancellationToken);
        await events.PublishAsync(new SystemDataImported(manifest.CoreVersion, manifest.GeneratedAt, plan.Tables.Count, plan.Rows, provisioned.Value.UserId), null, cancellationToken);
        await scope.CommitAsync(cancellationToken);
        return new ImportFullSummary(manifest.CoreVersion, manifest.GeneratedAt, plan.Tables.Count, plan.Rows, assetFiles, provisioned.Value.UserId, provisioned.Value.Username);
    }

    private static async Task LoadAsync(NpgsqlConnection connection, DatabaseCatalog catalog, OpenedExport opened, ImportPlan plan, CancellationToken cancellationToken)
    {
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        // The same session settings the export used, so every value parses back as it was written.
        await DatabaseRestorer.ExecuteAsync(connection, "SET LOCAL TIME ZONE 'UTC'", cancellationToken);
        await DatabaseRestorer.ExecuteAsync(connection, "SET LOCAL DateStyle = 'ISO, YMD'", cancellationToken);
        await DatabaseRestorer.TruncateAsync(connection, plan.TablesToEmpty, cancellationToken);
        foreach (var table in plan.Tables)
        {
            await LoadTableAsync(connection, table, opened, cancellationToken);
        }

        await DatabaseRestorer.ResetSequencesAsync(connection, catalog, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task LoadTableAsync(NpgsqlConnection connection, ImportTable table, OpenedExport opened, CancellationToken cancellationToken)
    {
        // A secret the export dropped but the table requires is given a default while the rows load, and the default is removed again right after.
        foreach (var (column, expression) in table.TemporaryDefaults)
        {
            await DatabaseRestorer.ExecuteAsync(connection, $"ALTER TABLE {table.Table.Qualified} ALTER COLUMN {TableInfo.Quote(column)} SET DEFAULT {expression}", cancellationToken);
        }

        // The entry was read and checked against the manifest while validating; the temporary file it lives in is private to this process.
        var entry = opened.Zip.GetEntry(table.File.Path) ?? throw new InvalidDataException($"The bundle has no entry {table.File.Path}.");
        using (var source = new StreamReader(entry.Open(), new UTF8Encoding(false)))
        await using (var target = await connection.BeginTextImportAsync(
            $"COPY {table.Table.Qualified} ({string.Join(", ", table.Columns.Select(TableInfo.Quote))}) FROM STDIN (FORMAT csv, HEADER true)",
            cancellationToken))
        {
            var buffer = new char[16384];
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }
        }

        foreach (var column in table.TemporaryDefaults.Keys)
        {
            await DatabaseRestorer.ExecuteAsync(connection, $"ALTER TABLE {table.Table.Qualified} ALTER COLUMN {TableInfo.Quote(column)} DROP DEFAULT", cancellationToken);
        }
    }

    private async Task<int> WriteAssetsAsync(OpenedExport opened, ImportPlan plan, CancellationToken cancellationToken)
    {
        var root = Path.GetFullPath(assetOptions.Value.Path);
        var written = 0;
        foreach (var asset in plan.Assets)
        {
            var relative = asset.Path["assets/".Length..];
            var full = Path.GetFullPath(Path.Combine(root, relative));
            if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                throw new InvalidDataException($"The asset path {asset.Path} escapes the asset store.");
            }

            var entry = opened.Zip.GetEntry(asset.Path) ?? throw new InvalidDataException($"The bundle has no asset {asset.Path}.");
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            var temporary = full + ".importing";
            await using (var source = entry.Open())
            await using (var target = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true))
            {
                await source.CopyToAsync(target, cancellationToken);
            }

            if (!string.Equals(await BackupHashes.Sha256FileAsync(temporary, cancellationToken), asset.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(temporary);
                throw new InvalidDataException($"The asset {asset.Path} does not match its checksum.");
            }

            File.Move(temporary, full, overwrite: true);
            written++;
        }

        return written;
    }
}
