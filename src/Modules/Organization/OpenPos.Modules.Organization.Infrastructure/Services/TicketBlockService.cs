// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Infrastructure.Services;

/// <summary>Implementation of <see cref="ITicketBlockService"/>: the block comes from the counter of the register under its row lock, the same one the sale numbering takes.</summary>
/// <param name="session">The shared database session.</param>
/// <param name="db">The Organization context, enlisted in the same transaction.</param>
/// <param name="clock">Source of the current instant.</param>
internal sealed class TicketBlockService(IDbSession session, OrganizationDbContext db, IClock clock) : ITicketBlockService
{
    /// <inheritdoc />
    public async Task<Result<TicketBlockInfo>> ReserveAsync(Guid terminalId, int blockSize, CancellationToken cancellationToken = default)
    {
        if (session.Transaction is null)
        {
            throw new InvalidOperationException("Ticket blocks must be reserved inside a transaction.");
        }

        var terminal = await session.QuerySingleOrDefaultAsync<TerminalRow>(
            "SELECT register_id, status FROM organization.terminals WHERE id = @terminalId FOR SHARE",
            new { terminalId },
            cancellationToken);
        if (terminal is null)
        {
            return TerminalErrors.NotFound();
        }

        if (terminal.Status != "ACTIVE")
        {
            return TerminalErrors.Revoked();
        }

        // Lock order: the terminal row (above, FOR SHARE) before the register row.
        // The same row lock as the sale numbering: online and offline numbers cannot overlap, and two terminals of a register queue here.
        var register = await session.QuerySingleOrDefaultAsync<RegisterRow>(
            "SELECT ticket_prefix, next_ticket_number FROM organization.registers WHERE id = @registerId FOR UPDATE",
            new { registerId = terminal.RegisterId },
            cancellationToken);
        if (register is null)
        {
            return RegisterErrors.NotFound();
        }

        var open = await session.ExecuteScalarAsync<int>(
            "SELECT count(*) FROM organization.ticket_number_blocks WHERE terminal_id = @terminalId AND closed_at IS NULL AND exhausted_at IS NULL",
            new { terminalId },
            cancellationToken);
        if (open >= TicketNumberBlock.MaxOpenPerTerminal)
        {
            return TerminalErrors.TicketBlockLimit();
        }

        await session.ExecuteAsync(
            "UPDATE organization.registers SET next_ticket_number = next_ticket_number + @blockSize WHERE id = @registerId",
            new { blockSize, registerId = terminal.RegisterId },
            cancellationToken);
        var block = TicketNumberBlock.Issue(terminal.RegisterId, terminalId, register.TicketPrefix, register.NextTicketNumber, blockSize, clock.UtcNow);
        db.TicketNumberBlocks.Add(block);
        await db.SaveChangesAsync(cancellationToken);
        return new TicketBlockInfo(block.Id, block.Prefix, block.RangeFrom, block.RangeTo);
    }

    /// <inheritdoc />
    public async Task<Result<ConsumedTicketNumber>> ConsumeAsync(Guid terminalId, Guid blockId, string ticketNumber, CancellationToken cancellationToken = default)
    {
        if (session.Transaction is null)
        {
            throw new InvalidOperationException("Ticket numbers must be consumed inside a transaction.");
        }

        var block = (await db.TicketNumberBlocks
            .FromSqlInterpolated($"SELECT * FROM organization.ticket_number_blocks WHERE id = {blockId} FOR UPDATE")
            .AsTracking()
            .ToListAsync(cancellationToken)).SingleOrDefault();
        if (block is null || block.TerminalId != terminalId)
        {
            return TerminalErrors.TicketNumberInvalid("the ticket block does not exist or belongs to another terminal");
        }

        if (block.ClosedAt is not null)
        {
            return TerminalErrors.TicketNumberInvalid("the ticket block is closed");
        }

        if (!block.TryParse(ticketNumber, out var number))
        {
            return TerminalErrors.TicketNumberInvalid($"'{ticketNumber}' is not a number of the block {block.Prefix}{block.RangeFrom}-{block.RangeTo}");
        }

        if (!block.Use(number, clock.UtcNow))
        {
            return TerminalErrors.TicketNumberInvalid($"'{ticketNumber}' was already used");
        }

        await db.SaveChangesAsync(cancellationToken);
        return new ConsumedTicketNumber(number, block.ExhaustedAt is not null);
    }

    private sealed class TerminalRow
    {
        public Guid RegisterId { get; set; }

        public string Status { get; set; } = string.Empty;
    }

    private sealed class RegisterRow
    {
        public string TicketPrefix { get; set; } = string.Empty;

        public long NextTicketNumber { get; set; }
    }
}
