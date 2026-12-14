// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Application.Settings;

/// <summary>GET and PATCH /settings/sync.</summary>
/// <param name="store">The settings store.</param>
/// <param name="actor">The current caller.</param>
/// <param name="audit">Audit log.</param>
/// <param name="clock">Source of the current instant.</param>
internal sealed class SyncSettingsHandlers(ISyncSettingsStore store, ICurrentActor actor, IAuditLog audit, IClock clock) :
    IQueryHandler<GetSyncSettingsQuery, SyncSettingsDto>,
    ICommandHandler<UpdateSyncSettingsCommand, SyncSettingsDto>
{
    /// <inheritdoc />
    public async Task<Result<SyncSettingsDto>> Handle(GetSyncSettingsQuery query, CancellationToken cancellationToken)
    {
        var (settings, stored) = await store.GetAsync(cancellationToken);
        return SyncSettingsDto.From(settings, stored);
    }

    /// <inheritdoc />
    public async Task<Result<SyncSettingsDto>> Handle(UpdateSyncSettingsCommand command, CancellationToken cancellationToken)
    {
        if (command.TicketBlockSize is null && command.ConflictPiiRetentionDays is null)
        {
            return Error.Validation("ticket_block_size", "send ticket_block_size or conflict_pii_retention_days", "required");
        }

        // Nothing stored yet is version 0 (the ETag of the GET); the row is created at version 1 and the client's 0 is then the one it saw.
        var (current, stored) = await store.GetAsync(cancellationToken);
        if ((stored ? current.Version : 0) != command.ExpectedVersion)
        {
            return Error.From(ErrorCodes.VersionMismatch, detail: $"expected {command.ExpectedVersion}, current {(stored ? current.Version : 0)}");
        }

        var settings = await store.GetForUpdateAsync(cancellationToken);
        var loadedVersion = stored ? command.ExpectedVersion : 1;
        var versionCheck = settings.EnsureVersion(loadedVersion);
        if (versionCheck.IsFailure)
        {
            return versionCheck.Error;
        }

        var before = new { ticket_block_size = settings.TicketBlockSize, conflict_pii_retention_days = settings.ConflictPiiRetentionDays };
        var updated = settings.Update(command.TicketBlockSize, command.ConflictPiiRetentionDays, actor.UserId, clock.UtcNow);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        store.SetExpectedVersion(settings, loadedVersion);
        await store.SaveAsync(cancellationToken);
        await audit.RecordAsync(
            new AuditEntry("sync.settings.updated", "sync_settings", "1", Before: before, After: new { ticket_block_size = settings.TicketBlockSize, conflict_pii_retention_days = settings.ConflictPiiRetentionDays }),
            cancellationToken);
        return SyncSettingsDto.From(settings, true);
    }
}
