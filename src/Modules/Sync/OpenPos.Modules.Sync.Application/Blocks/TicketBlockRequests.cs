// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Application.Blocks;

/// <summary>Public (authenticated by its device token): the terminal reserves a block of ticket numbers to sell offline (OFF-01 RN-3).</summary>
/// <param name="DeviceToken">The plain device token from the <c>X-Device-Token</c> header.</param>
public sealed record ReserveTicketBlockCommand(string? DeviceToken) : ICommand<TicketBlockDto>;

/// <summary>A block of consecutive ticket numbers reserved for a terminal.</summary>
/// <param name="Id">Identifier of the block.</param>
/// <param name="Prefix">Ticket prefix of the register.</param>
/// <param name="RangeFrom">First number of the block.</param>
/// <param name="RangeTo">Last number of the block.</param>
public sealed record TicketBlockDto(Guid Id, string Prefix, long RangeFrom, long RangeTo);
