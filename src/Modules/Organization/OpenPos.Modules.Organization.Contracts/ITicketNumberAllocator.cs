// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Modules.Organization.Contracts;

/// <summary>A consecutive ticket number: <see cref="Formatted"/> is <c>prefix + zero-padded number</c> (e.g. <c>A-00000042</c>).</summary>
public sealed record TicketNumber(string Prefix, long Number, string Formatted);

/// <summary>Gap-free ticket numbering per register (CFG-04: row lock inside the sale transaction).</summary>
public interface ITicketNumberAllocator
{
    /// <summary>
    /// Locks the register row (<c>SELECT ... FOR UPDATE</c>), returns the next number and increments the counter. It must run inside
    /// the sale's transaction: if that rolls back, the number is not consumed, so there are no gaps. Throws when no transaction is active.
    /// </summary>
    Task<TicketNumber> AllocateAsync(Guid registerId, CancellationToken cancellationToken = default);
}
