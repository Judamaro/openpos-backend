// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Persistence;

/// <summary>Model-building helpers for enums persisted as UPPER_SNAKE text.</summary>
public static class UpperSnakeEnumExtensions
{
    /// <summary>Maps the property to an UPPER_SNAKE text column with a length limit.</summary>
    /// <typeparam name="TEnum">The enum type.</typeparam>
    /// <param name="property">The property being configured.</param>
    /// <param name="maxLength">Maximum length of the text column.</param>
    /// <returns>The same <paramref name="property"/> builder, for chaining.</returns>
    public static PropertyBuilder<TEnum> HasUpperSnakeConversion<TEnum>(this PropertyBuilder<TEnum> property, int maxLength = 30)
        where TEnum : struct, Enum =>
        property.HasConversion(new UpperSnakeEnumConverter<TEnum>()).HasMaxLength(maxLength);
}
