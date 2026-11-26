// SPDX-License-Identifier: AGPL-3.0-or-later
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using OpenPos.Infrastructure.Json;

namespace OpenPos.Infrastructure.Persistence;

/// <summary>Stores an enum as UPPER_SNAKE text (<c>HalfUp</c> is stored as <c>HALF_UP</c>), the spelling of the API and of spec enums.</summary>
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

public static class UpperSnakeEnumExtensions
{
    /// <summary>Maps the property to an UPPER_SNAKE text column with a length limit.</summary>
    public static PropertyBuilder<TEnum> HasUpperSnakeConversion<TEnum>(this PropertyBuilder<TEnum> property, int maxLength = 30)
        where TEnum : struct, Enum =>
        property.HasConversion(new UpperSnakeEnumConverter<TEnum>()).HasMaxLength(maxLength);
}
