// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Application.Reports;

/// <summary>GET /branches/sync-status (OFF-04 RN-3): how up to date each branch of the caller is.</summary>
public sealed record SyncStatusQuery : IQuery<SyncStatusDto>;

/// <summary>The sync status of the branches of the caller.</summary>
/// <param name="Data">One entry per active branch in the scope of the caller.</param>
/// <param name="GeneratedAt">When the figures were read.</param>
public sealed record SyncStatusDto(IReadOnlyList<BranchSyncStatusDto> Data, DateTimeOffset GeneratedAt);

/// <summary>The sync status of one branch.</summary>
/// <param name="BranchId">The branch.</param>
/// <param name="BranchName">Its name.</param>
/// <param name="LastSyncAt">The oldest <c>last_seen_at</c> of its active terminals (the least up to date one), or null when it has none or none was seen.</param>
/// <param name="PendingOperations">The operations queued on its active terminals, added up from their heartbeats.</param>
/// <param name="OldestPendingAt">The oldest queued operation of the branch, or null when nothing is pending.</param>
/// <param name="Terminals">Its active terminals.</param>
public sealed record BranchSyncStatusDto(Guid BranchId, string BranchName, DateTimeOffset? LastSyncAt, int PendingOperations, DateTimeOffset? OldestPendingAt, IReadOnlyList<TerminalSyncStatusDto> Terminals);

/// <summary>What one terminal reported in its last heartbeat.</summary>
/// <param name="TerminalId">The terminal.</param>
/// <param name="Name">Its display name.</param>
/// <param name="RegisterId">Its register.</param>
/// <param name="LastSeenAt">The last heartbeat.</param>
/// <param name="PendingOperations">Operations queued on the device.</param>
/// <param name="OldestPendingAt">The oldest queued operation, if any.</param>
public sealed record TerminalSyncStatusDto(Guid TerminalId, string Name, Guid RegisterId, DateTimeOffset? LastSeenAt, int PendingOperations, DateTimeOffset? OldestPendingAt);

/// <summary>Handler of GET /branches/sync-status: <c>reports.sales.read</c> with branch scope; the data comes from the terminals contract of Organization.</summary>
/// <param name="terminals">The terminals contract.</param>
/// <param name="branches">The branch directory.</param>
/// <param name="branchScope">The branch scope of the caller.</param>
/// <param name="actor">The caller.</param>
/// <param name="clock">The clock.</param>
internal sealed class SyncStatusHandler(ITerminalSyncStatusReader terminals, IBranchDirectory branches, IBranchScopeResolver branchScope, ICurrentActor actor, IClock clock) : IQueryHandler<SyncStatusQuery, SyncStatusDto>
{
    /// <inheritdoc />
    public async Task<Result<SyncStatusDto>> Handle(SyncStatusQuery query, CancellationToken cancellationToken)
    {
        var scope = await branchScope.ResolveAsync(actor.UserId ?? Guid.Empty, PermissionCodes.ReportsSalesRead, cancellationToken);
        if (!scope.HasAny)
        {
            return ReportingErrors.NoBranchAccess(PermissionCodes.ReportsSalesRead);
        }

        var active = (await terminals.ListActiveAsync(scope.AllBranches ? null : scope.BranchIds, cancellationToken)).ToLookup(terminal => terminal.BranchId);
        var data = (await branches.ListAsync(cancellationToken))
            .Where(branch => branch.IsActive && scope.Covers(branch.Id))
            .Select(branch => Build(branch, active[branch.Id].ToList()))
            .ToList();
        return new SyncStatusDto(data, clock.UtcNow);
    }

    internal static BranchSyncStatusDto Build(BranchInfo branch, IReadOnlyList<TerminalSyncInfo> terminals) =>
        new(
            branch.Id,
            branch.Name,
            terminals.Where(terminal => terminal.LastSeenAt is not null).Select(terminal => terminal.LastSeenAt).Min(),
            terminals.Sum(terminal => terminal.PendingOperations),
            terminals.Where(terminal => terminal.OldestPendingAt is not null).Select(terminal => terminal.OldestPendingAt).Min(),
            [.. terminals.Select(terminal => new TerminalSyncStatusDto(terminal.TerminalId, terminal.Name, terminal.RegisterId, terminal.LastSeenAt, terminal.PendingOperations, terminal.OldestPendingAt))]);
}
