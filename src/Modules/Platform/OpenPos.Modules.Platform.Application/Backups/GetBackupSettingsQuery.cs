// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Backups;

/// <summary>GET /settings/backups.</summary>
public sealed record GetBackupSettingsQuery : IQuery<BackupSettingsDto>;
