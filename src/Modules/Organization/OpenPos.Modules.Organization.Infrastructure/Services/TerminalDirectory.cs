// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Services;

/// <summary>Dapper implementation of <see cref="ITerminalDirectory"/>.</summary>
/// <param name="session">The shared database session.</param>
/// <param name="hasher">Hashes device tokens.</param>
internal sealed class TerminalDirectory(IDbSession session, ITokenHasher hasher) : ITerminalDirectory
{
    private const string Select =
        """
        SELECT t.id, t.name, t.register_id, r.name AS register_name, r.branch_id, t.status, t.clock_skew_ms
          FROM organization.terminals t
          JOIN organization.registers r ON r.id = t.register_id
        """;

    /// <inheritdoc />
    public async Task<TerminalInfo?> ResolveByDeviceTokenAsync(string deviceToken, CancellationToken cancellationToken = default) =>
        string.IsNullOrWhiteSpace(deviceToken)
            ? null
            : Map(await session.QuerySingleOrDefaultAsync<Row>(Select + " WHERE t.device_token_hash = @hash", new { hash = hasher.Hash(deviceToken) }, cancellationToken));

    /// <inheritdoc />
    public async Task<TerminalInfo?> GetAsync(Guid terminalId, CancellationToken cancellationToken = default) =>
        Map(await session.QuerySingleOrDefaultAsync<Row>(Select + " WHERE t.id = @terminalId", new { terminalId }, cancellationToken));

    /// <inheritdoc />
    public async Task<bool> LockActiveAsync(Guid terminalId, CancellationToken cancellationToken = default) =>
        await session.QuerySingleOrDefaultAsync<string>("SELECT status FROM organization.terminals WHERE id = @terminalId FOR SHARE", new { terminalId }, cancellationToken) is { } status && status != "REVOKED";

    private static TerminalInfo? Map(Row? row) =>
        row is null
            ? null
            : new TerminalInfo(row.Id, row.Name, row.RegisterId, row.RegisterName, row.BranchId, row.Status == "REVOKED" ? TerminalState.Revoked : TerminalState.Active, row.ClockSkewMs);

    private sealed class Row
    {
        public Guid Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public Guid RegisterId { get; set; }

        public string RegisterName { get; set; } = string.Empty;

        public Guid BranchId { get; set; }

        public string Status { get; set; } = string.Empty;

        public long? ClockSkewMs { get; set; }
    }
}
