// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Persistence.Repositories;

/// <summary>EF Core and Dapper implementation of <see cref="IPairingCodeRepository"/>.</summary>
/// <param name="db">The module DbContext.</param>
/// <param name="session">The shared database session.</param>
internal sealed class PairingCodeRepository(OrganizationDbContext db, IDbSession session) : IPairingCodeRepository
{
    /// <inheritdoc />
    public void Add(TerminalPairingCode code) => db.TerminalPairingCodes.Add(code);

    /// <inheritdoc />
    public async Task<Guid?> TryConsumeAsync(string codeHash, DateTimeOffset now, CancellationToken cancellationToken) =>
        await session.QuerySingleOrDefaultAsync<Guid?>(
            """
            UPDATE organization.terminal_pairing_codes
               SET used_at = @now
             WHERE code_hash = @codeHash AND used_at IS NULL AND expires_at > @now
            RETURNING register_id
            """,
            new { codeHash, now = now.UtcDateTime },
            cancellationToken);
}
