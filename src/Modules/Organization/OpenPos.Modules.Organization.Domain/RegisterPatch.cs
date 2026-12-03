// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Domain;

/// <summary>Partial update of a register. Null means "unchanged". The branch and the code are immutable.</summary>
/// <param name="Name">New display name.</param>
/// <param name="TicketPrefix">New ticket prefix; unique among all registers.</param>
/// <param name="NextTicketNumber">New next ticket number; it can only go up.</param>
/// <param name="DefaultPrinterId">New default printer; <see cref="Guid.Empty"/> clears it.</param>
public sealed record RegisterPatch(
    string? Name = null,
    string? TicketPrefix = null,
    long? NextTicketNumber = null,
    Guid? DefaultPrinterId = null);
