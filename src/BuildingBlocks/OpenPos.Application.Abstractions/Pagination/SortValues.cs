// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Application.Abstractions.Pagination;

/// <summary>Conversion of sort key values to and from the text kept in a cursor, and their SQL casts.</summary>
internal static class SortValues
{
    public static string SqlType(SortType type) => type switch
    {
        SortType.Text => "text",
        SortType.Integer => "bigint",
        SortType.Decimal => "numeric",
        SortType.Timestamp => "timestamptz",
        _ => "uuid",
    };

    public static string Format(SortType type, object value) => type switch
    {
        SortType.Text => (string)value,
        SortType.Integer => Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
        SortType.Decimal => Convert.ToDecimal(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
        SortType.Timestamp => ToUtc(value).ToString("O", CultureInfo.InvariantCulture),
        _ => ((Guid)value).ToString("D", CultureInfo.InvariantCulture),
    };

    public static bool TryParse(SortType type, string? text, [NotNullWhen(true)] out object? value)
    {
        value = null;
        if (text is null)
        {
            return false;
        }

        switch (type)
        {
            case SortType.Text:
                value = text;
                return true;
            case SortType.Integer when long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var integer):
                value = integer;
                return true;
            case SortType.Decimal when decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var number):
                value = number;
                return true;
            case SortType.Timestamp when DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var moment):
                value = DateTime.SpecifyKind(moment.ToUniversalTime(), DateTimeKind.Utc);
                return true;
            case SortType.Guid when Guid.TryParse(text, out var identifier):
                value = identifier;
                return true;
            default:
                return false;
        }
    }

    private static DateTime ToUtc(object value) => value switch
    {
        DateTimeOffset offset => offset.UtcDateTime,
        DateTime { Kind: DateTimeKind.Local } local => local.ToUniversalTime(),
        DateTime moment => DateTime.SpecifyKind(moment, DateTimeKind.Utc),
        _ => throw new InvalidOperationException("A timestamp sort field must return a DateTime or DateTimeOffset."),
    };
}
