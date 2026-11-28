// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Printing;

/// <summary>Formats amounts for a printed ticket with explicit separators (no dependence on the ICU data of the host): Spanish locales use "." for thousands and "," for decimals.</summary>
internal static class MoneyFormatter
{
    /// <summary>Formats an amount with the decimals of the currency.</summary>
    /// <param name="value">The amount.</param>
    /// <param name="minorUnits">The decimals.</param>
    /// <param name="locale">The BCP 47 locale.</param>
    /// <returns>For example <c>35.700</c> or <c>1.234,50</c>.</returns>
    public static string Money(decimal value, int minorUnits, string locale)
    {
        var (thousands, decimals) = Separators(locale);
        var text = Math.Abs(value).ToString("F" + minorUnits, CultureInfo.InvariantCulture);
        var parts = text.Split('.');
        var integer = parts[0];
        var grouped = new System.Text.StringBuilder();
        for (var index = 0; index < integer.Length; index++)
        {
            if (index > 0 && (integer.Length - index) % 3 == 0)
            {
                grouped.Append(thousands);
            }

            grouped.Append(integer[index]);
        }

        var result = parts.Length > 1 ? grouped + decimals + parts[1] : grouped.ToString();
        return value < 0 ? "-" + result : result;
    }

    /// <summary>Formats a quantity: whole numbers without decimals, weights with up to 3.</summary>
    /// <param name="value">The quantity.</param>
    /// <param name="locale">The locale.</param>
    /// <returns>The text.</returns>
    public static string Quantity(decimal value, string locale)
    {
        var (_, decimals) = Separators(locale);
        return value.ToString("0.###", CultureInfo.InvariantCulture).Replace(".", decimals, StringComparison.Ordinal);
    }

    /// <summary>Formats a rate (0.19 as 19%).</summary>
    /// <param name="rate">The fraction.</param>
    /// <param name="locale">The locale.</param>
    /// <returns>The text.</returns>
    public static string Percent(decimal rate, string locale)
    {
        var (_, decimals) = Separators(locale);
        return (rate * 100m).ToString("0.##", CultureInfo.InvariantCulture).Replace(".", decimals, StringComparison.Ordinal) + "%";
    }

    private static (string Thousands, string Decimals) Separators(string locale) =>
        locale.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? (",", ".") : (".", ",");
}
