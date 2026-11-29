// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Backups;

/// <summary>POST /backups/{id}/restore: needs the current password of the administrator and the phrase <c>RESTAURAR</c>.</summary>
/// <param name="BackupId">The backup to restore.</param>
/// <param name="Password">The current password of the administrator.</param>
/// <param name="Confirmation">The confirmation phrase.</param>
[Audited(PermissionCodes.SystemBackupsManage)]
public sealed record RestoreBackupCommand(Guid BackupId, string Password, string Confirmation) : ICommand<RestoreResultDto>, INonTransactionalCommand
{
    /// <summary>The phrase the administrator must type to confirm a restore.</summary>
    public const string ConfirmationPhrase = "RESTAURAR";
}
