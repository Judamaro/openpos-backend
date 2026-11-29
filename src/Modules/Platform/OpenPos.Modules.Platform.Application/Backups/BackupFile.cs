// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Backups;

/// <summary>An open backup file ready to stream. The caller disposes the stream.</summary>
/// <param name="Content">The stream of the encrypted file.</param>
/// <param name="FileName">The download name.</param>
/// <param name="Length">The size of the file.</param>
public sealed record BackupFile(Stream Content, string FileName, long Length);
