// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Services;

/// <summary>Implementation of <see cref="ITicketNumberAllocator"/> with a row lock on the register.</summary>
/// <param name="session">The shared database session.</param>
internal sealed class TicketNumberAllocator(IDbSession session) : ITicketNumberAllocator
{
    /// <inheritdoc />
    public async Task<TicketNumber> AllocateAsync(Guid registerId, CancellationToken cancellationToken = default)
    {
        if (session.Transaction is null)
        {
            throw new InvalidOperationException("Ticket numbers must be allocated inside the sale transaction (otherwise the sequence could have gaps).");
        }

        var row = await session.QuerySingleOrDefaultAsync<Row>(
            "SELECT ticket_prefix, next_ticket_number FROM organization.registers WHERE id = @registerId FOR UPDATE",
            new { registerId },
            cancellationToken);
        if (row is null)
        {
            throw new DomainException(RegisterErrors.NotFound());
        }

        await session.ExecuteAsync(
            "UPDATE organization.registers SET next_ticket_number = next_ticket_number + 1 WHERE id = @registerId",
            new { registerId },
            cancellationToken);
        return new TicketNumber(row.TicketPrefix, row.NextTicketNumber, TicketNumbering.Format(row.TicketPrefix, row.NextTicketNumber));
    }

    private sealed class Row
    {
        public string TicketPrefix { get; set; } = string.Empty;

        public long NextTicketNumber { get; set; }
    }
}
