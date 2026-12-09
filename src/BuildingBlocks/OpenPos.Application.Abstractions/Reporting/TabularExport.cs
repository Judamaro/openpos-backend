// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Application.Abstractions.Reporting;

/// <summary>Kind of data of a report column; drives its formatting.</summary>
public enum TabularColumnKind
{
    /// <summary>Free text.</summary>
    Text,

    /// <summary>Whole number.</summary>
    Integer,

    /// <summary>Decimal number.</summary>
    Decimal,

    /// <summary>Amount of money in the column currency.</summary>
    Money,

    /// <summary>Calendar date.</summary>
    Date,

    /// <summary>Instant rendered in UTC.</summary>
    DateTime,

    /// <summary>True or false.</summary>
    Boolean,
}

/// <summary>
/// A column of a tabular report. <see cref="Currency"/> and <see cref="MinorUnits"/> are only meaningful for <see cref="TabularColumnKind.Money"/>:
/// the CSV header then reads <c>header (COP)</c> (REP-02 RN-1) and the values keep the minor units of the currency.
/// </summary>
/// <param name="Header">Column title.</param>
/// <param name="Kind">Kind of data.</param>
/// <param name="Currency">Currency code of a money column.</param>
/// <param name="MinorUnits">Decimals of a money column.</param>
public sealed record TabularColumn(string Header, TabularColumnKind Kind = TabularColumnKind.Text, string? Currency = null, int MinorUnits = 2)
{
    /// <summary>Creates a text column.</summary>
    /// <param name="header">Column title.</param>
    /// <returns>The column.</returns>
    public static TabularColumn Text(string header) => new(header);

    /// <summary>Creates an integer column.</summary>
    /// <param name="header">Column title.</param>
    /// <returns>The column.</returns>
    public static TabularColumn Integer(string header) => new(header, TabularColumnKind.Integer);

    /// <summary>Creates a decimal number column.</summary>
    /// <param name="header">Column title.</param>
    /// <returns>The column.</returns>
    public static TabularColumn Number(string header) => new(header, TabularColumnKind.Decimal);

    /// <summary>Creates a money column.</summary>
    /// <param name="header">Column title.</param>
    /// <param name="currency">Currency code shown in the header.</param>
    /// <param name="minorUnits">Decimals of the currency.</param>
    /// <returns>The column.</returns>
    public static TabularColumn Money(string header, string currency, int minorUnits) => new(header, TabularColumnKind.Money, currency, minorUnits);

    /// <summary>Creates a UTC date-time column.</summary>
    /// <param name="header">Column title.</param>
    /// <returns>The column.</returns>
    public static TabularColumn DateTimeUtc(string header) => new(header, TabularColumnKind.DateTime);

    /// <summary>Creates a boolean column.</summary>
    /// <param name="header">Column title.</param>
    /// <returns>The column.</returns>
    public static TabularColumn Flag(string header) => new(header, TabularColumnKind.Boolean);

    /// <summary>The header as it is written: money columns carry their currency.</summary>
    public string DisplayHeader => Kind == TabularColumnKind.Money && !string.IsNullOrEmpty(Currency) ? $"{Header} ({Currency})" : Header;
}

/// <summary>
/// A report as plain rows, independent of the output format. Cell values are <c>string</c>, numbers, <see cref="DateTimeOffset"/>,
/// <see cref="DateOnly"/>, <see cref="bool"/> or null. <see cref="Header"/> lists the lines of the PDF heading (business, range, filters,
/// generated at, user: REP-02 RN-2); the CSV only carries the table and, after it, the <see cref="Notes"/>.
/// </summary>
/// <param name="Title">Report title.</param>
/// <param name="FileBaseName">File name without extension.</param>
/// <param name="Columns">Column definitions.</param>
/// <param name="Rows">Row values, aligned with <paramref name="Columns"/>.</param>
/// <param name="Header">Lines of the PDF heading as label/value pairs.</param>
/// <param name="Notes">Warnings about the data (for instance the incomplete-data note of OFF-04): the CSV writes them after the table, the PDF between the heading and the table; none by default.</param>
public sealed record TabularReport(
    string Title,
    string FileBaseName,
    IReadOnlyList<TabularColumn> Columns,
    IReadOnlyList<IReadOnlyList<object?>> Rows,
    IReadOnlyList<KeyValuePair<string, string>> Header,
    IReadOnlyList<string>? Notes = null);

/// <summary>A generated file ready to be returned to the client.</summary>
/// <param name="Content">File bytes.</param>
/// <param name="ContentType">MIME type.</param>
/// <param name="FileName">Suggested file name.</param>
public sealed record ExportedFile(byte[] Content, string ContentType, string FileName);

/// <summary>Options of the CSV exporter.</summary>
/// <param name="Delimiter">Field delimiter.</param>
public sealed record CsvExportOptions(char Delimiter = ',');

/// <summary>Paper size of a PDF report (REP-02 RN-2).</summary>
public enum PdfPageSize
{
    /// <summary>ISO A4.</summary>
    A4,

    /// <summary>US Letter.</summary>
    Letter,
}

/// <summary>Options of the PDF exporter.</summary>
/// <param name="PageSize">Paper size.</param>
public sealed record PdfExportOptions(PdfPageSize PageSize = PdfPageSize.A4);

/// <summary>Formats shared by the exporters: invariant culture, dot as decimal separator and no thousands separator (REP-02 RN-1).</summary>
public static class TabularFormat
{
    /// <summary>Formats a cell value according to its column.</summary>
    /// <param name="value">Cell value.</param>
    /// <param name="column">Column the value belongs to.</param>
    /// <returns>The invariant-culture text.</returns>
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
    /// <param name="report">Report to export.</param>
    /// <param name="options">CSV options, or null for the defaults.</param>
    /// <returns>The CSV file.</returns>
    ExportedFile ToCsv(TabularReport report, CsvExportOptions? options = null);

    /// <summary>PDF (A4 or Letter) with the report heading and the table.</summary>
    /// <param name="report">Report to export.</param>
    /// <param name="options">PDF options, or null for A4.</param>
    /// <returns>The PDF file.</returns>
    ExportedFile ToPdf(TabularReport report, PdfExportOptions? options = null);
}
