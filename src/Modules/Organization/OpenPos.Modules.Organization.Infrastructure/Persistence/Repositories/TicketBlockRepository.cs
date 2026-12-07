// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Persistence.Repositories;

/// <summary>Dapper implementation of <see cref="ITicketBlockRepository"/> on the shared transaction.</summary>
/// <param name="session">The shared database session.</param>
internal sealed class TicketBlockRepository(IDbSession session) : ITicketBlockRepository
{
    /// <inheritdoc />
    public Task<int> CloseOpenOfTerminalsAsync(IReadOnlyCollection<Guid> terminalIds, DateTimeOffset now, CancellationToken cancellationToken) =>
        session.ExecuteAsync(
            """
            UPDATE organization.ticket_number_blocks
               SET closed_at = @now, updated_at = @now, version = version + 1
             WHERE terminal_id = ANY(@terminalIds) AND closed_at IS NULL AND exhausted_at IS NULL
            """,
            new { now, terminalIds = terminalIds.ToArray() },
            cancellationToken);
}
