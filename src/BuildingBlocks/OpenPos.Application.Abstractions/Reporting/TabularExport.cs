// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Globalization;

namespace OpenPos.Application.Abstractions.Reporting;

public enum TabularColumnKind
{
    Text,
    Integer,
    Decimal,
    Money,
    Date,
    DateTime,
    Boolean,
}

/// <summary>
/// A column of a tabular report. <see cref="Currency"/> and <see cref="MinorUnits"/> are only meaningful for <see cref="TabularColumnKind.Money"/>:
/// the CSV header then reads <c>header (COP)</c> (REP-02 RN-1) and the values keep the minor units of the currency.
/// </summary>
public sealed record TabularColumn(string Header, TabularColumnKind Kind = TabularColumnKind.Text, string? Currency = null, int MinorUnits = 2)
{
    public static TabularColumn Text(string header) => new(header);

    public static TabularColumn Integer(string header) => new(header, TabularColumnKind.Integer);

    public static TabularColumn Number(string header) => new(header, TabularColumnKind.Decimal);

    public static TabularColumn Money(string header, string currency, int minorUnits) => new(header, TabularColumnKind.Money, currency, minorUnits);

    public static TabularColumn DateTimeUtc(string header) => new(header, TabularColumnKind.DateTime);

    public static TabularColumn Flag(string header) => new(header, TabularColumnKind.Boolean);

    /// <summary>The header as it is written: money columns carry their currency.</summary>
    public string DisplayHeader => Kind == TabularColumnKind.Money && !string.IsNullOrEmpty(Currency) ? $"{Header} ({Currency})" : Header;
}

/// <summary>
/// A report as plain rows, independent of the output format. Cell values are <c>string</c>, numbers, <see cref="DateTimeOffset"/>,
/// <see cref="DateOnly"/>, <see cref="bool"/> or null. <see cref="Header"/> lists the lines of the PDF heading (business, range, filters,
/// generated at, user: REP-02 RN-2); the CSV only carries the table.
/// </summary>
public sealed record TabularReport(
    string Title,
    string FileBaseName,
    IReadOnlyList<TabularColumn> Columns,
    IReadOnlyList<IReadOnlyList<object?>> Rows,
    IReadOnlyList<KeyValuePair<string, string>> Header);

public sealed record ExportedFile(byte[] Content, string ContentType, string FileName);

public sealed record CsvExportOptions(char Delimiter = ',');

/// <summary>Formats shared by the exporters: invariant culture, dot as decimal separator and no thousands separator (REP-02 RN-1).</summary>
public static class TabularFormat
{
    public static string Cell(object? value, TabularColumn column) => value switch
    {
        null => string.Empty,
        string text => text,
        bool flag => flag ? "true" : "false",
        DateTimeOffset moment => moment.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
        DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        decimal number when column.Kind == TabularColumnKind.Money => number.ToString("F" + Math.Clamp(column.MinorUnits, 0, 4), CultureInfo.InvariantCulture),
        decimal number => number.ToString("0.####", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };
}

/// <summary>
/// Turns a <see cref="TabularReport"/> into a file. Shared by every report that offers <c>format=csv|pdf</c> (cash differences now,
/// the Reporting module in F6).
/// </summary>
public interface ITabularExporter
{
    /// <summary>UTF-8 with BOM, one header row, dot decimals, no thousands separators, RFC 4180 quoting.</summary>
    ExportedFile ToCsv(TabularReport report, CsvExportOptions? options = null);

    /// <summary>A4 PDF with the report heading and the table.</summary>
    ExportedFile ToPdf(TabularReport report);
}
