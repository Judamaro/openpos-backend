// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Application.Settings;

/// <summary>GET /settings/sync.</summary>
public sealed record GetSyncSettingsQuery : IQuery<SyncSettingsDto>;

/// <summary>PATCH /settings/sync (OFF-01 RN-3): a field that is not sent keeps its value.</summary>
/// <param name="ExpectedVersion">The version from <c>If-Match</c>.</param>
/// <param name="TicketBlockSize">How many consecutive ticket numbers a terminal reserves at once (10 to 10,000).</param>
/// <param name="ConflictPiiRetentionDays">Days a resolved duplicate-customer conflict keeps the personal data it copied (7 to 3,650).</param>
[Audited(PermissionCodes.SettingsBranchesManage)]
public sealed record UpdateSyncSettingsCommand(int ExpectedVersion, int? TicketBlockSize, int? ConflictPiiRetentionDays = null) : ICommand<SyncSettingsDto>;

/// <summary>Response model: the offline settings.</summary>
/// <param name="TicketBlockSize">How many consecutive ticket numbers a terminal reserves at once.</param>
/// <param name="ConflictPiiRetentionDays">Days a resolved duplicate-customer conflict keeps the personal data it copied.</param>
/// <param name="Version">The version of the settings row (0 while nothing is stored).</param>
public sealed record SyncSettingsDto(int TicketBlockSize, int ConflictPiiRetentionDays, int Version) : IVersioned
{
    /// <summary>Maps the settings.</summary>
    /// <param name="settings">The settings.</param>
    /// <param name="stored">Whether the row exists in the database.</param>
    /// <returns>The DTO.</returns>
    public static SyncSettingsDto From(SyncSettings settings, bool stored) => new(settings.TicketBlockSize, settings.ConflictPiiRetentionDays, stored ? settings.Version : 0);
}
