// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Application.Terminals;

/// <summary>
/// Revokes terminals with every side effect of CFG-04: the device tokens stop authenticating, the auth sessions are revoked, and each
/// terminal leaves an audit entry and a <c>terminal.revoked</c> event. Shared by the revoke endpoint and the deactivation of a register.
/// </summary>
/// <param name="unitOfWork">Persists the changes.</param>
/// <param name="blocks">Closes the ticket number blocks of the terminals (OFF-01 RN-3).</param>
/// <param name="sessions">Revokes the auth sessions of a terminal.</param>
/// <param name="clock">Source of the current instant.</param>
/// <param name="audit">Audit log.</param>
/// <param name="events">Outbox publisher.</param>
public sealed class TerminalRevoker(
    IOrganizationUnitOfWork unitOfWork,
    ITicketBlockRepository blocks,
    ISessionRevocation sessions,
    IClock clock,
    IAuditLog audit,
    IEventBus events)
{
    /// <summary>Revokes the terminals that are still active; the already revoked ones are ignored.</summary>
    /// <param name="terminals">The tracked terminals.</param>
    /// <param name="branchId">Branch of the register the terminals belong to.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>How many terminals were revoked by this call.</returns>
    public async Task<int> RevokeAsync(IReadOnlyList<Terminal> terminals, Guid branchId, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var revoked = terminals.Where(terminal => terminal.Revoke(now)).ToList();
        if (revoked.Count == 0)
        {
            return 0;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await blocks.CloseOpenOfTerminalsAsync([.. revoked.Select(terminal => terminal.Id)], now, cancellationToken);
        foreach (var terminal in revoked)
        {
            var sessionsRevoked = await sessions.RevokeTerminalSessionsAsync(terminal.Id, cancellationToken);
            await audit.RecordAsync(
                new AuditEntry(
                    "terminal.revoked",
                    "terminal",
                    terminal.Id.ToString(),
                    After: new { terminal.Name, sessions_revoked = sessionsRevoked },
                    TerminalId: terminal.Id,
                    BranchId: branchId),
                cancellationToken);
            await events.PublishAsync(new TerminalRevoked(terminal.Id, terminal.RegisterId, branchId, terminal.Name, sessionsRevoked), branchId, cancellationToken);
        }

        return revoked.Count;
    }
}
