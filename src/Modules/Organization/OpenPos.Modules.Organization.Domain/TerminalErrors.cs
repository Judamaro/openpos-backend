// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Domain;

/// <summary>Catalog of the expected errors of terminals and their pairing (the codes are those of Annex C of the spec).</summary>
public static class TerminalErrors
{
    /// <summary>The terminal does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound() => Error.NotFound("Terminal not found");

    /// <summary>The terminal was revoked.</summary>
    /// <returns>UNAUTHENTICATED.</returns>
    public static Error Revoked() => Error.From(ErrorCodes.Unauthenticated, detail: "The terminal was revoked");

    /// <summary>The request carries no device token.</summary>
    /// <returns>UNAUTHENTICATED.</returns>
    public static Error DeviceTokenRequired() => Error.From(ErrorCodes.Unauthenticated, detail: "X-Device-Token is required");

    /// <summary>No terminal has the device token.</summary>
    /// <returns>UNAUTHENTICATED.</returns>
    public static Error UnknownDeviceToken() => Error.From(ErrorCodes.Unauthenticated, detail: "Unknown device token");

    /// <summary>The pairing code is wrong, expired, used or points to an inactive register.</summary>
    /// <returns>PAIRING_CODE_INVALID.</returns>
    public static Error PairingCodeInvalid() => Error.From(ErrorCodes.PairingCodeInvalid, detail: "The pairing code is invalid, expired or already used");

    /// <summary>The terminal already holds the most ticket blocks it may have unused.</summary>
    /// <returns>TICKET_BLOCK_LIMIT.</returns>
    public static Error TicketBlockLimit() =>
        Error.From(ErrorCodes.TicketBlockLimit, detail: $"The terminal already holds {TicketNumberBlock.MaxOpenPerTerminal} ticket blocks that are not used up");

    /// <summary>The ticket number of an offline sale cannot be taken from a block of the terminal.</summary>
    /// <param name="detail">Why the number is refused.</param>
    /// <returns>TICKET_NUMBER_INVALID.</returns>
    public static Error TicketNumberInvalid(string detail) => Error.From(ErrorCodes.TicketNumberInvalid, detail: detail);
}
