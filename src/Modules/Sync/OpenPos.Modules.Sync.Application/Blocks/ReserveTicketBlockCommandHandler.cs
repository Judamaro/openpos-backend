// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Application.Blocks;

/// <summary>Handler of <see cref="ReserveTicketBlockCommand"/>.</summary>
/// <param name="terminals">Resolves the terminal of the device token.</param>
/// <param name="blocks">Reserves the block from the register counter.</param>
/// <param name="settings">The offline settings.</param>
/// <param name="audit">Audit log.</param>
internal sealed class ReserveTicketBlockCommandHandler(
    ITerminalDirectory terminals,
    ITicketBlockService blocks,
    ISyncSettingsReader settings,
    IAuditLog audit) : ICommandHandler<ReserveTicketBlockCommand, TicketBlockDto>
{
    /// <inheritdoc />
    public async Task<Result<TicketBlockDto>> Handle(ReserveTicketBlockCommand command, CancellationToken cancellationToken)
    {
        var terminal = await TerminalAccess.AuthenticateAsync(terminals, command.DeviceToken, cancellationToken);
        if (terminal.IsFailure)
        {
            return terminal.Error;
        }

        var size = await settings.GetTicketBlockSizeAsync(cancellationToken);
        var block = await blocks.ReserveAsync(terminal.Value.TerminalId, size, cancellationToken);
        if (block.IsFailure)
        {
            return block.Error;
        }

        var issued = block.Value;
        await audit.RecordAsync(
            new AuditEntry(
                "sync.ticket_block.issued",
                "ticket_number_block",
                issued.Id.ToString(),
                After: new { terminal_id = terminal.Value.TerminalId, register_id = terminal.Value.RegisterId, issued.Prefix, range_from = issued.RangeFrom, range_to = issued.RangeTo },
                TerminalId: terminal.Value.TerminalId,
                BranchId: terminal.Value.BranchId),
            cancellationToken);
        return new TicketBlockDto(issued.Id, issued.Prefix, issued.RangeFrom, issued.RangeTo);
    }
}
