// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Application.Abstractions.Reporting;

/// <summary>How a report is rendered: format plus the CSV delimiter and the PDF paper size (REP-02 RN-1 and RN-2).</summary>
/// <param name="Format">File format.</param>
/// <param name="Delimiter">CSV field delimiter.</param>
/// <param name="PageSize">PDF paper size.</param>
public sealed record ReportExportOptions(ExportFormat Format, char Delimiter = ',', PdfPageSize PageSize = PdfPageSize.A4)
{
    /// <summary>Parses the <c>format</c>, <c>delimiter</c> and <c>page_size</c> query parameters.</summary>
    /// <param name="format">The <c>format</c> value: absent or <c>json</c> means no export.</param>
    /// <param name="delimiter">The <c>delimiter</c> value: a single character, or <c>comma</c>, <c>semicolon</c>, <c>tab</c>, <c>pipe</c>.</param>
    /// <param name="pageSize">The <c>page_size</c> value: <c>a4</c> or <c>letter</c>.</param>
    /// <returns>The options, null when the caller wants JSON, or a validation failure.</returns>
    public static Result<ReportExportOptions?> Parse(string? format, string? delimiter, string? pageSize)
    {
        if (string.IsNullOrWhiteSpace(format) || format.Equals("json", StringComparison.OrdinalIgnoreCase))
        {
            return Result<ReportExportOptions?>.Success(null);
        }

        ExportFormat parsedFormat;
        if (format.Equals("csv", StringComparison.OrdinalIgnoreCase))
        {
            parsedFormat = ExportFormat.Csv;
        }
        else if (format.Equals("pdf", StringComparison.OrdinalIgnoreCase))
        {
            parsedFormat = ExportFormat.Pdf;
        }
        else
        {
            return Error.Validation("format", "must be json, csv or pdf", "invalid");
        }

        var parsedDelimiter = ',';
        if (!string.IsNullOrEmpty(delimiter))
        {
            switch (delimiter.ToLowerInvariant())
            {
                case "comma" or ",":
                    parsedDelimiter = ',';
                    break;
                case "semicolon" or ";":
                    parsedDelimiter = ';';
                    break;
                case "tab" or "\t":
                    parsedDelimiter = '\t';
                    break;
                case "pipe" or "|":
                    parsedDelimiter = '|';
                    break;
                default:
                    return Error.Validation("delimiter", "must be comma, semicolon, tab or pipe", "invalid");
            }
        }

        var parsedPage = PdfPageSize.A4;
        if (!string.IsNullOrEmpty(pageSize))
        {
            if (pageSize.Equals("letter", StringComparison.OrdinalIgnoreCase))
            {
                parsedPage = PdfPageSize.Letter;
            }
            else if (!pageSize.Equals("a4", StringComparison.OrdinalIgnoreCase))
            {
                return Error.Validation("page_size", "must be a4 or letter", "invalid");
            }
        }

        return new ReportExportOptions(parsedFormat, parsedDelimiter, parsedPage);
    }

    /// <summary>Renders a report with these options.</summary>
    /// <param name="exporter">The exporter.</param>
    /// <param name="report">The report.</param>
    /// <returns>The file.</returns>
    public ExportedFile Render(ITabularExporter exporter, TabularReport report) =>
        Format == ExportFormat.Csv ? exporter.ToCsv(report, new CsvExportOptions(Delimiter)) : exporter.ToPdf(report, new PdfExportOptions(PageSize));
}
