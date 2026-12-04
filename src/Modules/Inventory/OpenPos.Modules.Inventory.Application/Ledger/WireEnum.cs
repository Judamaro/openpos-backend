// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Application.Ledger;

/// <summary>Parses the UPPER_SNAKE or any-case names of enums that arrive as strings in a request.</summary>
internal static class WireEnum
{
    /// <summary>Parses a name; numbers and unknown names are rejected.</summary>
    /// <typeparam name="TEnum">The enum type.</typeparam>
    /// <param name="value">The text sent by the client.</param>
    /// <param name="parsed">The enum value when successful.</param>
    /// <returns>True when the text is the name of a member.</returns>
    public static bool TryParse<TEnum>(string? value, out TEnum parsed)
        where TEnum : struct, Enum
    {
        parsed = default;
        return !string.IsNullOrWhiteSpace(value)
            && value.Trim().All(character => char.IsLetter(character) || character == '_')
            && Enum.TryParse(value.Trim().Replace("_", string.Empty, StringComparison.Ordinal), ignoreCase: true, out parsed);
    }
}
