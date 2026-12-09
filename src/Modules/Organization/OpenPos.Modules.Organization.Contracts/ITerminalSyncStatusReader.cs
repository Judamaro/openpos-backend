// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Contracts;

/// <summary>What an active terminal reported in its last heartbeat about its offline queue (OFF-01 RN-5).</summary>
/// <param name="TerminalId">Identifier of the terminal.</param>
/// <param name="Name">Display name of the device.</param>
/// <param name="RegisterId">Register the terminal is paired to.</param>
/// <param name="BranchId">Branch of the register.</param>
/// <param name="LastSeenAt">Instant of the last heartbeat, if any.</param>
/// <param name="PendingOperations">Operations queued offline on the device at the last heartbeat.</param>
/// <param name="OldestPendingAt">Creation instant of the oldest queued operation, if any.</param>
public sealed record TerminalSyncInfo(Guid TerminalId, string Name, Guid RegisterId, Guid BranchId, DateTimeOffset? LastSeenAt, int PendingOperations, DateTimeOffset? OldestPendingAt);

/// <summary>Implemented by Organization: how up to date the terminals are, for the sync status of the branches and for the incomplete-data marker of the reports (OFF-04).</summary>
public interface ITerminalSyncStatusReader
{
    /// <summary>Lists the active (not revoked) terminals of some branches.</summary>
    /// <param name="branchIds">Only these branches, or null for all.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The terminals, ordered by branch, register and name.</returns>
    Task<IReadOnlyList<TerminalSyncInfo>> ListActiveAsync(IReadOnlyCollection<Guid>? branchIds, CancellationToken cancellationToken = default);
}
