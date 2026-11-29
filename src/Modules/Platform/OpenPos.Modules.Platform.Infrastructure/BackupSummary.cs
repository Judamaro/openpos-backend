// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure;

/// <summary>What <c>pos backup</c> reports.</summary>
/// <param name="Id">The backup id.</param>
/// <param name="FileName">The file written to the backups folder.</param>
/// <param name="SizeBytes">Size of the encrypted file.</param>
/// <param name="Checksum">SHA-256 of the file.</param>
public sealed record BackupSummary(Guid Id, string FileName, long SizeBytes, string Checksum);
