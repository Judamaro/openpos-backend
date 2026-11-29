// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Backups;

/// <summary>POST /backups: a manual backup right now. It manages its own short transactions because the dump takes as long as it takes.</summary>
[Audited(PermissionCodes.SystemBackupsManage)]
public sealed record CreateBackupCommand : ICommand<BackupDto>, INonTransactionalCommand;
