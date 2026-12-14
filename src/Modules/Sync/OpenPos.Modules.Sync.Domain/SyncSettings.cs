// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Domain;

/// <summary>Business-wide offline settings (single row): the size of the ticket number blocks of OFF-01 RN-3 and the retention of the personal data of conflicts.</summary>
public sealed class SyncSettings : AuditedRow
{
    /// <summary>Required by Entity Framework Core.</summary>
    private SyncSettings()
    {
    }

    /// <summary>Gets the key of the single settings row (always 1).</summary>
    public short Id { get; private set; } = 1;

    /// <summary>Gets how many consecutive ticket numbers a terminal reserves at once (10 to 10,000).</summary>
    public int TicketBlockSize { get; private set; } = SyncLimits.DefaultTicketBlockSize;

    /// <summary>Gets how many days a resolved <c>CUSTOMER_DUPLICATE</c> conflict keeps the personal data it copied (7 to 3,650).</summary>
    public int ConflictPiiRetentionDays { get; private set; } = SyncLimits.DefaultConflictPiiRetentionDays;

    /// <summary>Gets the high-water mark of the repair job of <c>sales.sales.sync_applied</c>: the latest <c>received_at</c> of a sale operation it has seen (ADR 0017 section 15); null before its first run.</summary>
    public DateTimeOffset? SalesSyncAppliedScannedUntil { get; private set; }

    /// <summary>Gets the user that made the last update, if known.</summary>
    public Guid? UpdatedBy { get; private set; }

    /// <summary>Creates the default settings.</summary>
    /// <returns>Settings with the defaults of the spec.</returns>
    public static SyncSettings Defaults() => new();

    /// <summary>Compares the version sent by the client (<c>If-Match</c>) with the stored one.</summary>
    /// <param name="expectedVersion">The version the client believes the settings have.</param>
    /// <returns>Success when they match, VERSION_MISMATCH otherwise.</returns>
    public Result EnsureVersion(int expectedVersion) =>
        Version == expectedVersion
            ? Result.Success()
            : Result.Failure(Error.From(ErrorCodes.VersionMismatch, detail: $"expected {expectedVersion}, current {Version}"));

    /// <summary>Applies a partial update; a null value keeps the current one.</summary>
    /// <param name="ticketBlockSize">The new block size, or null.</param>
    /// <param name="conflictPiiRetentionDays">The new retention of the personal data of resolved conflicts, or null.</param>
    /// <param name="by">The user.</param>
    /// <param name="now">The current instant.</param>
    /// <returns>Success, or a validation error (nothing changes then).</returns>
    public Result Update(int? ticketBlockSize, int? conflictPiiRetentionDays, Guid? by, DateTimeOffset now)
    {
        if (ticketBlockSize is { } size && !SyncLimits.IsValidTicketBlockSize(size))
        {
            return Error.Validation("ticket_block_size", $"must be between {SyncLimits.MinTicketBlockSize} and {SyncLimits.MaxTicketBlockSize}", "invalid");
        }

        if (conflictPiiRetentionDays is { } days && !SyncLimits.IsValidConflictPiiRetentionDays(days))
        {
            return Error.Validation("conflict_pii_retention_days", $"must be between {SyncLimits.MinConflictPiiRetentionDays} and {SyncLimits.MaxConflictPiiRetentionDays}", "invalid");
        }

        TicketBlockSize = ticketBlockSize ?? TicketBlockSize;
        ConflictPiiRetentionDays = conflictPiiRetentionDays ?? ConflictPiiRetentionDays;
        UpdatedAt = now;
        UpdatedBy = by;
        return Result.Success();
    }
}
