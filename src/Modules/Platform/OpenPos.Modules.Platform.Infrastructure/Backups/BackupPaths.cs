// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Backups;

/// <summary>Where backup files live: the destination of the settings, or <c>Backups:Path</c>, recorded in <c>backups.destinations</c>.</summary>
internal static class BackupPaths
{
    /// <summary>Resolves the destination folder for new backups.</summary>
    /// <param name="settings">The backup settings.</param>
    /// <param name="options">The backup options.</param>
    /// <returns>The absolute folder.</returns>
    public static string Directory(BackupSettings settings, BackupOptions options) =>
        System.IO.Path.GetFullPath(settings.DestinationPath ?? options.Path);

    /// <summary>Builds the <c>destinations</c> JSON of a backup.</summary>
    /// <param name="directory">The folder.</param>
    /// <returns>The JSON.</returns>
    public static string DestinationsJson(string directory) =>
        JsonSerializer.Serialize(new[] { new { type = "local", path = directory } });

    /// <summary>Finds the folder a backup was written to.</summary>
    /// <param name="backup">The backup.</param>
    /// <param name="fallback">The folder to use when the backup records none.</param>
    /// <returns>The folder.</returns>
    public static string DirectoryOf(Backup backup, string fallback)
    {
        if (backup.Destinations is { } json && JsonNode.Parse(json) is JsonArray { Count: > 0 } destinations && destinations[0]?["path"]?.GetValue<string>() is { } path)
        {
            return path;
        }

        return fallback;
    }
}
