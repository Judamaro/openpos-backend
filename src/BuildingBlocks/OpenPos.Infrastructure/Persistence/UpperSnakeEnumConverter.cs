// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Persistence;

/// <summary>Stores an enum as UPPER_SNAKE text (<c>HalfUp</c> is stored as <c>HALF_UP</c>), the spelling of the API and of spec enums.</summary>
/// <typeparam name="TEnum">The enum type.</typeparam>
public sealed class UpperSnakeEnumConverter<TEnum>() : ValueConverter<TEnum, string>(
    value => ToText(value),
    text => FromText(text))
    where TEnum : struct, Enum
{
    private static readonly Dictionary<string, TEnum> Lookup =
        Enum.GetValues<TEnum>().ToDictionary(ToText, value => value, StringComparer.Ordinal);

    private static string ToText(TEnum value) => NamingHelper.ToSnakeCase(value.ToString()).ToUpperInvariant();

    private static TEnum FromText(string text) => Lookup[text];
}
