// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Services;

/// <summary>Dapper implementation of <see cref="IBranchDirectory"/>.</summary>
/// <param name="session">The shared database session.</param>
internal sealed class BranchDirectory(IDbSession session) : IBranchDirectory
{
    private const string BranchSelect = "SELECT id, code, name, timezone, is_main, status FROM organization.branches";

    /// <inheritdoc />
    public async Task<BranchInfo?> GetAsync(Guid branchId, CancellationToken cancellationToken = default) =>
        Map(await session.QuerySingleOrDefaultAsync<BranchRow>(BranchSelect + " WHERE id = @branchId", new { branchId }, cancellationToken));

    /// <inheritdoc />
    public async Task<BranchInfo?> GetMainAsync(CancellationToken cancellationToken = default) =>
        Map(await session.QuerySingleOrDefaultAsync<BranchRow>(BranchSelect + " WHERE is_main", cancellationToken: cancellationToken));

    /// <inheritdoc />
    public async Task<IReadOnlyList<BranchInfo>> ListAsync(CancellationToken cancellationToken = default) =>
        (await session.QueryAsync<BranchRow>(BranchSelect + " ORDER BY name", cancellationToken: cancellationToken)).Select(row => Map(row)!).ToList();

    /// <inheritdoc />
    public Task<RegisterInfo?> GetRegisterAsync(Guid registerId, CancellationToken cancellationToken = default) =>
        ReadRegisterAsync(registerId, string.Empty, cancellationToken);

    /// <inheritdoc />
    public Task<RegisterInfo?> GetRegisterSharedLockAsync(Guid registerId, CancellationToken cancellationToken = default) =>
        ReadRegisterAsync(registerId, " FOR SHARE OF r", cancellationToken);

    private async Task<RegisterInfo?> ReadRegisterAsync(Guid registerId, string lockClause, CancellationToken cancellationToken)
    {
        var row = await session.QuerySingleOrDefaultAsync<RegisterRow>(
            "SELECT r.id, r.branch_id, r.code, r.name, r.ticket_prefix, r.status, b.status AS branch_status "
            + "FROM organization.registers r JOIN organization.branches b ON b.id = r.branch_id WHERE r.id = @registerId" + lockClause,
            new { registerId },
            cancellationToken);
        return row is null ? null : new RegisterInfo(row.Id, row.BranchId, row.Code, row.Name, row.TicketPrefix, row.Status == "ACTIVE" && row.BranchStatus == "ACTIVE");
    }

    private static BranchInfo? Map(BranchRow? row) =>
        row is null ? null : new BranchInfo(row.Id, row.Code, row.Name, row.Timezone, row.IsMain, row.Status == "ACTIVE");

    private sealed class BranchRow
    {
        public Guid Id { get; set; }

        public string Code { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public string? Timezone { get; set; }

        public bool IsMain { get; set; }

        public string Status { get; set; } = string.Empty;
    }

    private sealed class RegisterRow
    {
        public Guid Id { get; set; }

        public Guid BranchId { get; set; }

        public string Code { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public string TicketPrefix { get; set; } = string.Empty;

        public string Status { get; set; } = string.Empty;

        public string BranchStatus { get; set; } = string.Empty;
    }
}
