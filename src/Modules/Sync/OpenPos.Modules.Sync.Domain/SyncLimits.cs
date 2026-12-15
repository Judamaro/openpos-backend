// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Domain;

/// <summary>Limits and defaults of the offline support (OFF-01).</summary>
public static class SyncLimits
{
    /// <summary>Default size of a ticket number block.</summary>
    public const int DefaultTicketBlockSize = 200;

    /// <summary>Smallest allowed ticket block size.</summary>
    public const int MinTicketBlockSize = 10;

    /// <summary>Largest allowed ticket block size.</summary>
    public const int MaxTicketBlockSize = 10_000;

    /// <summary>Most hops followed along a chain of id aliases (a customer merged into one that was merged again).</summary>
    public const int MaxAliasDepth = 8;

    /// <summary>
    /// Safety bound on the hops of a chain of recorded merges that the archived-contact release walks (a survivor merged again and again). Real chains are far shorter: reaching it means
    /// corrupted data, and the release leaves the record untouched.
    /// </summary>
    public const int MaxMergeChainLength = 1000;

    /// <summary>Most attempts the archived-contact release makes for one merge when the customer that finally stayed changes under the locks.</summary>
    public const int ArchivedContactReleaseAttempts = 8;

    /// <summary>Default days a resolved conflict keeps the personal data it copied (ADR 0017 section 13).</summary>
    public const int DefaultConflictPiiRetentionDays = 90;

    /// <summary>Smallest allowed retention of the personal data of conflicts, in days.</summary>
    public const int MinConflictPiiRetentionDays = 7;

    /// <summary>Largest allowed retention of the personal data of conflicts, in days.</summary>
    public const int MaxConflictPiiRetentionDays = 3650;

    /// <summary>Most conflicts the retention job redacts in one batch.</summary>
    public const int PiiRedactionBatchSize = 200;

    /// <summary>Most sale operations the repair of <c>sync_applied</c> hands to Sales at once.</summary>
    public const int SalesBackfillBatchSize = 300;

    /// <summary>Most resolved merges the one-shot release of archived customers contact walks per batch (each customer in its own transaction).</summary>
    public const int ArchivedContactBatchSize = 200;

    /// <summary>Most operations a push batch may carry (OFF-02 RN-1).</summary>
    public const int MaxPushOperations = 100;

    /// <summary>Longest note of the resolution of a conflict (OFF-03 RN-4).</summary>
    public const int MaxConflictNoteLength = 500;

    /// <summary>How long an open conflict may wait before it is flagged as overdue (OFF-03 RN-6).</summary>
    public static readonly TimeSpan ConflictOverdue = TimeSpan.FromHours(48);

    /// <summary>How long an offline bundle is valid after it is issued.</summary>
    public static readonly TimeSpan BundleValidity = TimeSpan.FromHours(24);

    /// <summary>Tells whether a ticket block size is within the allowed range.</summary>
    /// <param name="size">The size.</param>
    /// <returns>True when it is between the minimum and the maximum.</returns>
    public static bool IsValidTicketBlockSize(int size) => size is >= MinTicketBlockSize and <= MaxTicketBlockSize;

    /// <summary>Tells whether a retention of the personal data of conflicts is within the allowed range.</summary>
    /// <param name="days">The retention in days.</param>
    /// <returns>True when it is between the minimum and the maximum.</returns>
    public static bool IsValidConflictPiiRetentionDays(int days) => days is >= MinConflictPiiRetentionDays and <= MaxConflictPiiRetentionDays;
}
