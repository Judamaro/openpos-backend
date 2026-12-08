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
}
