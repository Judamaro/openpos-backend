// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Import;

/// <summary>
/// <c>pos import-full</c> (OSS-05): loads an export-all bundle (plain ZIP or the password-encrypted envelope) into a fresh installation. Nothing is written
/// before the bundle is validated (<see cref="ExportBundleValidator"/>) and the target is known to be fresh (<see cref="FreshInstallCheck"/>). The whole import is
/// ONE transaction on the owner connection, like a restore: it takes the setup lock (<see cref="SetupLock"/>, so it cannot interleave with the setup wizard) and
/// checks freshness again, then <c>TRUNCATE</c>s the entities of the bundle (reference data seeded by the migrations is reloaded from the bundle too), runs
/// <c>COPY ... FROM STDIN (FORMAT csv, HEADER true)</c> in dependency order, moves the sequences past the loaded values and, through a scope whose session adopts that
/// same connection and transaction, creates (or takes over) the administrator of the command, appends the <c>system.data.imported</c> audit entry (the audit chain
/// is not imported, its hashes are not exported; the live chain gets this one entry so it keeps verifying), marks the setup completed and writes the
/// <see cref="SystemDataImported"/> event to the outbox. Either everything commits or nothing does. The asset files are staged and verified before the transaction
/// and moved into place only after it committed (<see cref="StagedAssets"/>); maintenance mode is on from before the transaction until the assets are published.
/// The export carries no secrets, so imported users get a placeholder that no hash verifies (<see cref="ImportedCredentials"/>) and must have their password
/// reset; API keys are not imported.
/// </summary>
/// <param name="dataSource">Source of the lock connection.</param>
/// <param name="settings">Connection strings; the load uses the one with DDL rights.</param>
/// <param name="validator">Validates the bundle.</param>
/// <param name="maintenance">The maintenance-mode switch.</param>
/// <param name="identity">Validates the administrator before anything is touched.</param>
/// <param name="scopes">Creates the scope whose session joins the import transaction.</param>
/// <param name="assetOptions">The asset store options.</param>
/// <param name="logger">The logger.</param>
internal sealed class FullImportService(
    NpgsqlDataSource dataSource,
    DatabaseSettings settings,
    ExportBundleValidator validator,
    IMaintenanceSwitch maintenance,
    IIdentityProvisioning identity,
    IServiceScopeFactory scopes,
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
            StagedAssets staged;
            try
            {
                staged = await StagedAssets.StageAsync(opened, plan, assetOptions.Value.Path, cancellationToken);
            }
            catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                return PlatformErrors.BackupIncompatible("The assets of the bundle could not be staged: " + exception.Message);
            }

            using (staged)
            {
                await maintenance.SetAsync(true, cancellationToken);
                try
                {
                    var imported = await ImportInOneTransactionAsync(connection, catalog, opened, plan, staged.Count, request, cancellationToken);
                    if (imported.IsFailure)
                    {
                        return imported;
                    }

                    try
                    {
                        staged.Publish();
                    }
                    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                    {
                        logger.LogError(exception, "The data of {File} was imported but its asset files could not be published", path);
                        return Error.From(ErrorCodes.InternalError, detail: "The data was imported but the asset files could not be published (they were not changed): " + exception.Message);
                    }

                    return imported;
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
            }
        }
    }

    private async Task<Result<ImportFullSummary>> ImportInOneTransactionAsync(
        NpgsqlConnection connection,
        DatabaseCatalog catalog,
        OpenedExport opened,
        ImportPlan plan,
        int assetFiles,
        UpsertAdministratorRequest request,
        CancellationToken cancellationToken)
    {
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);

        // The setup wizard takes the same transaction-scoped lock before it reads the setup state: after it, the target can no longer change under the import.
        await DatabaseRestorer.ExecuteAsync(connection, $"SELECT pg_advisory_xact_lock({SetupLock.Key})", cancellationToken);
        var reasons = await FreshInstallCheck.FindReasonsAsync(connection, cancellationToken);
        if (reasons.Count > 0)
        {
            return PlatformErrors.ImportTargetNotFresh(reasons);
        }

        await LoadAsync(connection, catalog, opened, plan, cancellationToken);

        // A new scope, so nothing was bound to a connection yet: its session joins the load transaction and so do the DbContexts, audit and outbox resolved from it.
        await using var scope = scopes.CreateAsyncScope();
        scope.ServiceProvider.GetRequiredService<IUnitOfWork>().Adopt(connection, transaction);
        var provisioned = await scope.ServiceProvider.GetRequiredService<IIdentityProvisioning>().UpsertAdministratorAsync(request, cancellationToken);
        if (provisioned.IsFailure)
        {
            return provisioned.Error;
        }

        var manifest = opened.Manifest;
        await scope.ServiceProvider.GetRequiredService<IAuditLog>().RecordAsync(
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
        await scope.ServiceProvider.GetRequiredService<ISystemStateStore>().SetAsync(SystemStateKeys.SetupCompleted, "true", cancellationToken);
        await scope.ServiceProvider.GetRequiredService<IEventBus>()
            .PublishAsync(new SystemDataImported(manifest.CoreVersion, manifest.GeneratedAt, plan.Tables.Count, plan.Rows, provisioned.Value.UserId), null, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new ImportFullSummary(manifest.CoreVersion, manifest.GeneratedAt, plan.Tables.Count, plan.Rows, assetFiles, provisioned.Value.UserId, provisioned.Value.Username);
    }

    private static async Task LoadAsync(NpgsqlConnection connection, DatabaseCatalog catalog, OpenedExport opened, ImportPlan plan, CancellationToken cancellationToken)
    {
        // The same session settings the export used, so every value parses back as it was written.
        await DatabaseRestorer.ExecuteAsync(connection, "SET LOCAL TIME ZONE 'UTC'", cancellationToken);
        await DatabaseRestorer.ExecuteAsync(connection, "SET LOCAL DateStyle = 'ISO, YMD'", cancellationToken);
        await DatabaseRestorer.TruncateAsync(connection, plan.TablesToEmpty, cancellationToken);
        foreach (var table in plan.Tables)
        {
            await LoadTableAsync(connection, table, opened, cancellationToken);
        }

        await DatabaseRestorer.ResetSequencesAsync(connection, catalog, cancellationToken);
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
}
