// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure;

/// <summary>
/// The operator's entry point to the platform functions for the <c>pos</c> command line, which composes the modules without HTTP and, like every host,
/// only references the Infrastructure project of a module: backup, restore and the full export work while the API is down.
/// </summary>
/// <param name="backups">The backup service.</param>
/// <param name="bundles">The export bundle definitions.</param>
/// <param name="services">The service provider of the scope, for the import (its service is internal to the module).</param>
public sealed class PlatformOperations(IBackupService backups, IEnumerable<IExportBundleDefinition> bundles, IServiceProvider services)
{
    /// <summary>The phrase that confirms a restore, the same one the API asks for.</summary>
    public const string RestoreConfirmationPhrase = RestoreBackupCommand.ConfirmationPhrase;

    /// <summary>The phrase that confirms <c>pos import-full</c> when <c>--yes</c> is not given.</summary>
    public const string ImportConfirmationPhrase = "IMPORTAR";

    /// <summary>Takes a manual backup now.</summary>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>The written backup, or why it failed.</returns>
    public async Task<Result<BackupSummary>> BackupAsync(CancellationToken cancellationToken)
    {
        var result = await backups.CreateAsync(BackupKind.Manual, null, cancellationToken);
        return result.IsFailure
            ? result.Error
            : new BackupSummary(result.Value.Id, result.Value.FileName ?? string.Empty, result.Value.SizeBytes ?? 0, result.Value.Checksum ?? string.Empty);
    }

    /// <summary>Restores a backup file (see <see cref="IBackupService.RestoreFileAsync"/>).</summary>
    /// <param name="path">The backup file.</param>
    /// <param name="keyBase64">The key of the file; null uses <c>Backups__EncryptionKey</c>.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>What was restored, or why it was refused.</returns>
    public async Task<Result<RestoreSummary>> RestoreAsync(string path, string? keyBase64, CancellationToken cancellationToken)
    {
        var result = await backups.RestoreFileAsync(path, keyBase64, null, cancellationToken);
        return result.IsFailure
            ? result.Error
            : new RestoreSummary(result.Value.BackupFile, result.Value.PreRestoreBackupId, result.Value.Tables, result.Value.Rows, result.Value.AssetFiles);
    }

    /// <summary>Builds the full data export and writes it to a file.</summary>
    /// <param name="output">The file to write.</param>
    /// <param name="password">The password that encrypts the ZIP, or null for a plain ZIP.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>How many records and bytes were written.</returns>
    public async Task<ExportSummary> ExportAllAsync(string output, string? password, CancellationToken cancellationToken)
    {
        var parameters = string.IsNullOrEmpty(password) ? ExportAllParameters.Plain : ExportAllParameters.FromPassword(password);
        var bundle = bundles.Single(candidate => candidate.Name == ExportAllBundle.Name);
        var built = await bundle.BuildAsync(parameters.ToJson(), cancellationToken);
        await File.WriteAllBytesAsync(output, built.File.Content, cancellationToken);
        return new ExportSummary(built.RecordCount, built.File.Content.Length, parameters.Encrypted);
    }

    /// <summary>Loads an export-all bundle into a fresh installation (OSS-05).</summary>
    /// <param name="path">The <c>.zip</c> or <c>.zip.enc</c> bundle.</param>
    /// <param name="password">The password of an encrypted bundle, or null.</param>
    /// <param name="administratorUsername">The administrator to create (or take over) in the new installation.</param>
    /// <param name="administratorPassword">The password of that administrator.</param>
    /// <param name="cancellationToken">Token that cancels the operation.</param>
    /// <returns>What was loaded, or why the import was refused.</returns>
    public Task<Result<ImportFullSummary>> ImportFullAsync(string path, string? password, string administratorUsername, string administratorPassword, CancellationToken cancellationToken) =>
        services.GetRequiredService<FullImportService>().ImportAsync(path, password, administratorUsername, administratorPassword, cancellationToken);
}
