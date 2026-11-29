// SPDX-License-Identifier: AGPL-3.0-or-later

// Same module list as the hosts (migrations and handlers of every module must be known to the CLI).
IModuleInstaller[] modules = [new PlatformModuleInstaller(), new OrganizationModuleInstaller(), new IdentityModuleInstaller(), new CatalogModuleInstaller(), new InventoryModuleInstaller(), new CashModuleInstaller(), new CustomersModuleInstaller(), new SalesModuleInstaller(), new ReportingModuleInstaller()];

// Commands of the operator. They talk to the database and the folders directly (never to the API), so they work with the API stopped.
var root = new RootCommand("OpenPOS command line: operational tasks for self-hosters.");

var migrate = new Command("migrate", "Applies pending database migrations of every module (takes the migration advisory lock).");
migrate.SetAction(async (_, cancellationToken) =>
{
    await using var provider = CliServices.Build(modules);
    await provider.GetRequiredService<MigrationRunner>().MigrateAsync(cancellationToken);
    Console.WriteLine("Migrations applied.");
    return 0;
});
root.Subcommands.Add(migrate);

var backup = new Command("backup", "Takes a backup now: consistent dump of every table, the assets and a manifest, zipped and encrypted with Backups__EncryptionKey (SEG-02).");
backup.SetAction(async (_, cancellationToken) =>
{
    await using var provider = CliServices.Build(modules);
    await using var scope = provider.CreateAsyncScope();
    var result = await scope.ServiceProvider.GetRequiredService<PlatformOperations>().BackupAsync(cancellationToken);
    if (result.IsFailure)
    {
        Console.Error.WriteLine($"Backup failed: {result.Error.Code} {result.Error.Detail}");
        return 1;
    }

    var created = result.Value;
    Console.WriteLine($"Backup {created.Id} written: {created.FileName} ({created.SizeBytes} bytes, sha256 {created.Checksum}).");
    return 0;
});
root.Subcommands.Add(backup);

var restore = new Command("restore", "Restores a backup file: pre-restore backup, maintenance mode, every table and asset replaced, migrations applied (SEG-02).");
var restoreFile = new Option<string>("--file") { Description = "The backup file (.opbak).", Required = true };
var restoreKey = new Option<string?>("--key") { Description = "The AES-256 key of the file as base64 (32 bytes); defaults to Backups__EncryptionKey." };
var restoreYes = new Option<bool>("--yes") { Description = "Skips the confirmation prompt." };
restore.Options.Add(restoreFile);
restore.Options.Add(restoreKey);
restore.Options.Add(restoreYes);
restore.SetAction(async (parseResult, cancellationToken) =>
{
    var file = parseResult.GetValue(restoreFile)!;
    if (!parseResult.GetValue(restoreYes))
    {
        Console.Error.Write("This replaces ALL data of the installation with the content of the backup. Type RESTAURAR to continue: ");
        if (!string.Equals(Console.ReadLine()?.Trim(), PlatformOperations.RestoreConfirmationPhrase, StringComparison.Ordinal))
        {
            Console.Error.WriteLine("Cancelled.");
            return 1;
        }
    }

    await using var provider = CliServices.Build(modules);

    // A fresh database has no tables yet: bring the structure up to date first, then load the backup into it.
    await provider.GetRequiredService<MigrationRunner>().MigrateAsync(cancellationToken);
    await using var scope = provider.CreateAsyncScope();
    var result = await scope.ServiceProvider.GetRequiredService<PlatformOperations>().RestoreAsync(file, parseResult.GetValue(restoreKey), cancellationToken);
    if (result.IsFailure)
    {
        Console.Error.WriteLine($"Restore failed: {result.Error.Code} {result.Error.Detail}");
        return 1;
    }

    var restored = result.Value;
    Console.WriteLine($"Restored {restored.BackupFile}: {restored.Tables} tables, {restored.Rows} rows, {restored.AssetFiles} asset files. Pre-restore backup: {restored.PreRestoreBackupId}. Restart the API and the worker.");
    return 0;
});
root.Subcommands.Add(restore);

var exportAll = new Command("export-all", "Writes the full data export (CSV per entity, manifest.json, schema.json, assets; no secrets) to a file (OSS-05).");
var exportOutput = new Option<string>("--output") { Description = "The file to write.", Required = true };
var exportPassword = new Option<string?>("--password") { Description = "Encrypts the ZIP with AES-256-GCM (key derived from the password with PBKDF2)." };
exportAll.Options.Add(exportOutput);
exportAll.Options.Add(exportPassword);
exportAll.SetAction(async (parseResult, cancellationToken) =>
{
    await using var provider = CliServices.Build(modules);
    await using var scope = provider.CreateAsyncScope();
    var exported = await scope.ServiceProvider.GetRequiredService<PlatformOperations>().ExportAllAsync(parseResult.GetValue(exportOutput)!, parseResult.GetValue(exportPassword), cancellationToken);
    Console.WriteLine($"Export written: {exported.Records} records, {exported.Bytes} bytes{(exported.Encrypted ? ", encrypted" : string.Empty)}.");
    return 0;
});
root.Subcommands.Add(exportAll);

// `import-full` (RN-6 of OSS-05, loading an export into a fresh installation) is a documented follow-up: see docs/adr/0009-f7-decisions.md.
return await root.Parse(args).InvokeAsync();
