// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Backups;

/// <summary>GET /backups/{id}/download: the encrypted file of a completed backup.</summary>
/// <param name="BackupId">The backup.</param>
[Audited(PermissionCodes.SystemBackupsManage)]
public sealed record DownloadBackupQuery(Guid BackupId) : IQuery<BackupFile>;
