// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Domain;

/// <summary>Zero-padded ticket numbers: <c>prefix + number</c> padded to a fixed width.</summary>
public static class TicketNumbering
{
    /// <summary>Width of the zero-padded number.</summary>
    public const int Digits = 8;

    /// <summary>Formats a ticket number.</summary>
    /// <param name="prefix">Prefix of the register.</param>
    /// <param name="number">Consecutive number.</param>
    /// <returns>The prefix followed by the zero-padded number.</returns>
    public static string Format(string prefix, long number) => prefix + number.ToString($"D{Digits}", System.Globalization.CultureInfo.InvariantCulture);
}
