// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text;

namespace OpenPos.Infrastructure.Json;

public static class NamingHelper
{
    /// <summary>PascalCase to snake_case (<c>MaxDiscountPercent</c> becomes <c>max_discount_percent</c>).</summary>
    public static string ToSnakeCase(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return name;
        }

        var sb = new StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c))
            {
                var prevLowerOrDigit = i > 0 && (char.IsLower(name[i - 1]) || char.IsDigit(name[i - 1]));
                var nextLower = i + 1 < name.Length && char.IsLower(name[i + 1]);
                if (i > 0 && (prevLowerOrDigit || (char.IsUpper(name[i - 1]) && nextLower)))
                {
                    sb.Append('_');
                }

                sb.Append(char.ToLowerInvariant(c));
            }
            else
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }

    /// <summary>Converts a path like <c>Lines[0].UnitPrice</c> to <c>lines[0].unit_price</c>.</summary>
    public static string ToSnakeCasePath(string path) =>
        string.Join('.', path.Split('.').Select(ToSnakeCase));
}
