// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Reports;

/// <summary>A terminal with offline operations that are not in the server yet, so the report may be missing sales (OFF-04 RN-4).</summary>
/// <param name="BranchId">The branch of the terminal.</param>
/// <param name="TerminalId">The terminal.</param>
/// <param name="PendingOperations">Operations queued on the device at its last heartbeat.</param>
/// <param name="OldestPendingAt">Creation instant of the oldest queued operation.</param>
public sealed record IncompleteDataDto(Guid BranchId, Guid TerminalId, int PendingOperations, DateTimeOffset OldestPendingAt);

/// <summary>Finds which active terminals of a report's scope can still deliver data that belongs to its period.</summary>
/// <param name="terminals">The terminals contract of Organization.</param>
public sealed class IncompleteDataService(ITerminalSyncStatusReader terminals)
{
    /// <summary>
    /// The rule: a terminal makes a report incomplete when its <c>oldest_pending_at</c> is earlier than <paramref name="periodEnd"/>, the exclusive end of
    /// the period. The operations still queued were created at or after <c>oldest_pending_at</c> and will be dated by their <c>issued_at</c> on any day
    /// from that one on, so they can fall in a period that starts before or after <c>oldest_pending_at</c>: only a period that closes before the oldest
    /// queued operation is safe. Asking for "oldest inside [from, to]" would miss a period that ends later than the oldest operation and starts earlier.
    /// </summary>
    /// <param name="oldestPendingAt">The oldest queued operation of the terminal, or null when it has none.</param>
    /// <param name="periodEnd">The instant the period ends (exclusive): the start of the day after the last day.</param>
    /// <returns>True when the period can be affected.</returns>
    public static bool Affects(DateTimeOffset? oldestPendingAt, DateTimeOffset periodEnd) => oldestPendingAt is { } oldest && oldest < periodEnd;

    /// <summary>Lists the active terminals of the scope that make a period incomplete.</summary>
    /// <param name="branchIds">The branches of the report, or null for all.</param>
    /// <param name="periodEnd">The exclusive end of the period.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The incomplete markers, ordered by branch and terminal; empty when none.</returns>
    public async Task<IReadOnlyList<IncompleteDataDto>> FindAsync(IReadOnlyCollection<Guid>? branchIds, DateTimeOffset periodEnd, CancellationToken cancellationToken)
    {
        var active = await terminals.ListActiveAsync(branchIds, cancellationToken);
        return [.. active.Where(terminal => Affects(terminal.OldestPendingAt, periodEnd)).Select(terminal => new IncompleteDataDto(terminal.BranchId, terminal.TerminalId, terminal.PendingOperations, terminal.OldestPendingAt!.Value))];
    }

    /// <summary>The text an export carries as its note.</summary>
    /// <param name="incomplete">The markers of the report.</param>
    /// <returns>The note, or null when the report is complete.</returns>
    public static string? Note(IReadOnlyList<IncompleteDataDto> incomplete) =>
        incomplete.Count == 0
            ? null
            : "Hay operaciones offline sin sincronizar que pueden cambiar estas cifras: "
              + string.Join("; ", incomplete.Select(item => $"terminal {item.TerminalId} (sucursal {item.BranchId}): {item.PendingOperations} pendientes desde {item.OldestPendingAt.UtcDateTime:yyyy-MM-dd HH:mm} UTC"));
}
