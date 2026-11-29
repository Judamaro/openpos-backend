// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Backups;

/// <summary>Options of the backup subsystem, bound from the <c>Backups</c> configuration section (SEG-02).</summary>
internal sealed class BackupOptions
{
    /// <summary>Name of the configuration section.</summary>
    public const string Section = "Backups";

    /// <summary>Gets or sets the AES-256 key as base64 of 32 bytes. It lives outside the database: without it backups refuse to run.</summary>
    public string? EncryptionKey { get; set; }

    /// <summary>Gets or sets the default destination folder (the <c>backups</c> volume of the compose file); the settings of the installation can override it.</summary>
    public string Path { get; set; } = "backups";

    /// <summary>Gets or sets a value indicating whether the API process stops itself after a restore so the container supervisor restarts it with fresh caches.</summary>
    public bool RestartAfterRestore { get; set; }

    /// <summary>Parses a base64 AES-256 key.</summary>
    /// <param name="base64">The configured text.</param>
    /// <returns>The 32 key bytes, or null when the text is missing or not exactly 32 bytes of base64.</returns>
    public static byte[]? ParseKey(string? base64)
    {
        if (string.IsNullOrWhiteSpace(base64))
        {
            return null;
        }

        try
        {
            var key = Convert.FromBase64String(base64.Trim());
            return key.Length == 32 ? key : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
