// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Domain;

/// <summary>A cash register (caja) of a branch. Owns the gap-free ticket counter (CFG-04).</summary>
public sealed class Register : AggregateRoot<Guid>
{
    /// <summary>Required by Entity Framework Core.</summary>
    private Register()
    {
    }

    /// <summary>Gets the branch the register belongs to.</summary>
    public Guid BranchId { get; private set; }

    /// <summary>Gets the code of the register, unique within its branch.</summary>
    public string Code { get; private set; } = string.Empty;

    /// <summary>Gets the display name.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets the prefix of the ticket numbers of this register.</summary>
    public string TicketPrefix { get; private set; } = string.Empty;

    /// <summary>Gets the number the next sale of this register receives. Only the allocator, under a row lock, increments it.</summary>
    public long NextTicketNumber { get; private set; } = 1;

    /// <summary>Gets whether the register can be used.</summary>
    public RegisterStatus Status { get; private set; } = RegisterStatus.Active;

    /// <summary>Gets the default receipt printer, if any.</summary>
    public Guid? DefaultPrinterId { get; private set; }

    /// <summary>Creates an active register whose ticket counter starts at 1.</summary>
    /// <param name="branchId">Branch the register belongs to.</param>
    /// <param name="code">Register code; normalized to upper case.</param>
    /// <param name="name">Display name.</param>
    /// <param name="ticketPrefix">Prefix of the ticket numbers.</param>
    /// <returns>The new register.</returns>
    public static Register Create(Guid branchId, string code, string name, string ticketPrefix) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            BranchId = branchId,
            Code = code.Trim().ToUpperInvariant(),
            Name = name.Trim(),
            TicketPrefix = ticketPrefix.Trim(),
            NextTicketNumber = 1,
        };
}
