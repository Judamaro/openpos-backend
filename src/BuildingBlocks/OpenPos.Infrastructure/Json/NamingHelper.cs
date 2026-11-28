// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Json;

/// <summary>Name-casing helpers shared by validation, persistence and logging.</summary>
internal static class NamingHelper
{
    /// <summary>PascalCase to snake_case (<c>MaxDiscountPercent</c> becomes <c>max_discount_percent</c>).</summary>
    /// <param name="name">The PascalCase name.</param>
    /// <returns>The snake_case name; empty or null input is returned unchanged.</returns>
    public static string ToSnakeCase(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return name;
        }

        var builder = new StringBuilder(name.Length + 4);
        for (var index = 0; index < name.Length; index++)
        {
            var character = name[index];
            if (char.IsUpper(character))
            {
                var prevLowerOrDigit = index > 0 && (char.IsLower(name[index - 1]) || char.IsDigit(name[index - 1]));
                var nextLower = index + 1 < name.Length && char.IsLower(name[index + 1]);
                if (index > 0 && (prevLowerOrDigit || (char.IsUpper(name[index - 1]) && nextLower)))
                {
                    builder.Append('_');
                }

                builder.Append(char.ToLowerInvariant(character));
            }
            else
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }

    /// <summary>Converts a path like <c>Lines[0].UnitPrice</c> to <c>lines[0].unit_price</c>.</summary>
    /// <param name="path">Dot-separated property path.</param>
    /// <returns>The path with every segment in snake_case.</returns>
    public static string ToSnakeCasePath(string path) =>
        string.Join('.', path.Split('.').Select(ToSnakeCase));
}
