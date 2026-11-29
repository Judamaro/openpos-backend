// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Printing;

/// <summary>
/// The abstract print commands (TIC-01 RN-3) travel through the Mustache output as characters of the Unicode private use area; the parser turns
/// them into <see cref="PrintOp"/>s and each renderer into its own language. Data values are cleaned of these characters.
/// </summary>
internal static class PrintMarkers
{
    public const char BoldOn = '';
    public const char BoldOff = '';
    public const char CenterOn = '';
    public const char CenterOff = '';
    public const char RightOn = '';
    public const char RightOff = '';
    public const char BigOn = '';
    public const char BigOff = '';
    public const char ColsOn = '';
    public const char ColsOff = '';
    public const char Rule = '';
    public const char Cut = '';
    public const char Drawer = '';
    public const char QrOn = '';
    public const char QrOff = '';
    public const char Logo = '';

    /// <summary>Whether the character is a command marker.</summary>
    /// <param name="value">The character.</param>
    /// <returns>True inside the reserved range.</returns>
    public static bool IsMarker(char value) => value is >= '' and <= '';

    /// <summary>Removes the markers from a data value so that user text cannot inject commands; also keeps <c>|</c> for the column helper out.</summary>
    /// <param name="value">The text.</param>
    /// <returns>The clean text.</returns>
    public static string Clean(string? value) =>
        value is null ? string.Empty : new string([.. value.Where(character => !IsMarker(character) && character != '\r').Select(character => character == '|' ? '/' : character)]);
}
