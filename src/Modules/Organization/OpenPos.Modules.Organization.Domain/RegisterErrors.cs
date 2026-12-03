// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Domain;

/// <summary>Catalog of the expected errors of cash registers (the codes are those of Annex C of the spec).</summary>
public static class RegisterErrors
{
    /// <summary>The register does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound() => Error.NotFound("Register not found");

    /// <summary>Another register of the branch has the code.</summary>
    /// <returns>REGISTER_CODE_TAKEN.</returns>
    public static Error CodeTaken() => Error.From(ErrorCodes.RegisterCodeTaken, detail: "The register code is already used in the branch");

    /// <summary>Another register has the ticket prefix.</summary>
    /// <returns>TICKET_PREFIX_TAKEN.</returns>
    public static Error TicketPrefixTaken() => Error.From(ErrorCodes.TicketPrefixTaken, detail: "The ticket prefix is already used by another register");

    /// <summary>The next ticket number would go down, which would repeat issued numbers.</summary>
    /// <param name="current">The current next ticket number.</param>
    /// <returns>TICKET_NUMBER_DECREASE.</returns>
    public static Error TicketNumberDecrease(long current) =>
        Error.From(ErrorCodes.TicketNumberDecrease, detail: $"next_ticket_number can only increase (current {current})");

    /// <summary>The register (or its branch) is inactive.</summary>
    /// <returns>REGISTER_INACTIVE.</returns>
    public static Error Inactive() => Error.From(ErrorCodes.RegisterInactive, detail: "The register is inactive");

    /// <summary>The register has an OPEN or CLOSING cash session.</summary>
    /// <returns>REGISTER_HAS_OPEN_SESSION.</returns>
    public static Error HasOpenSession() => Error.From(ErrorCodes.RegisterHasOpenSession, detail: "Close the cash session of the register first");
}
