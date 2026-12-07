// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Modules.Organization.Contracts;

/// <summary>A block of consecutive ticket numbers reserved for a terminal.</summary>
/// <param name="Id">Identifier of the block.</param>
/// <param name="Prefix">Ticket prefix of the register.</param>
/// <param name="RangeFrom">First number of the block.</param>
/// <param name="RangeTo">Last number of the block.</param>
public sealed record TicketBlockInfo(Guid Id, string Prefix, long RangeFrom, long RangeTo);

/// <summary>Reserves ticket number blocks from the counter of a register so a terminal can sell offline (OFF-01 RN-3).</summary>
public interface ITicketBlockService
{
    /// <summary>
    /// Under the row lock of the register, takes <c>next_ticket_number</c> as the start of a block and advances the counter by
    /// <paramref name="blockSize"/>. Fails with <c>TICKET_BLOCK_LIMIT</c> when the terminal already holds two blocks it has not used up.
    /// It must run inside a transaction.
    /// </summary>
    /// <param name="terminalId">The active terminal that receives the block.</param>
    /// <param name="blockSize">How many numbers the block has.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The block, or TICKET_BLOCK_LIMIT, or NOT_FOUND when the terminal or its register do not exist.</returns>
    /// <exception cref="InvalidOperationException">No transaction is active.</exception>
    Task<Result<TicketBlockInfo>> ReserveAsync(Guid terminalId, int blockSize, CancellationToken cancellationToken = default);
}
