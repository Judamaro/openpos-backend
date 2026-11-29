// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Backups;

/// <summary>Warns at startup when <c>Backups:EncryptionKey</c> is missing or malformed: backups and restores will refuse to run (SEG-02 RN-2).</summary>
/// <param name="options">The backup options.</param>
/// <param name="logger">The logger.</param>
internal sealed class BackupKeyStartupCheck(IOptions<BackupOptions> options, ILogger<BackupKeyStartupCheck> logger) : IHostedService
{
    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (BackupOptions.ParseKey(options.Value.EncryptionKey) is null)
        {
            logger.LogWarning(
                "Backups:EncryptionKey is not set (or is not base64 of 32 bytes): backups will refuse to run. Generate one with: openssl rand -base64 32");
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
