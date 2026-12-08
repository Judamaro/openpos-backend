// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Reporting;

/// <summary>CSV and PDF output of <see cref="TabularReport"/> (REP-02 RN-1 and RN-2).</summary>
internal sealed class TabularExporter : ITabularExporter
{
    private static readonly UTF8Encoding Utf8WithBom = new(encoderShouldEmitUTF8Identifier: true);

    /// <inheritdoc />
    public ExportedFile ToCsv(TabularReport report, CsvExportOptions? options = null)
    {
        var delimiter = (options ?? new CsvExportOptions()).Delimiter;
        var text = new StringBuilder();
        text.AppendJoin(delimiter, report.Columns.Select(column => Escape(column.DisplayHeader, delimiter))).Append("\r\n");
        foreach (var row in report.Rows)
        {
            for (var i = 0; i < report.Columns.Count; i++)
            {
                if (i > 0)
                {
                    text.Append(delimiter);
                }

                text.Append(Escape(TabularFormat.Cell(i < row.Count ? row[i] : null, report.Columns[i]), delimiter));
            }

            text.Append("\r\n");
        }

        if (report.Notes is { Count: > 0 } notes)
        {
            text.Append("\r\n");
            foreach (var note in notes)
            {
                text.Append(Escape(note, delimiter)).Append("\r\n");
            }
        }

        var content = Utf8WithBom.GetPreamble().Concat(Utf8WithBom.GetBytes(text.ToString())).ToArray();
        return new ExportedFile(content, "text/csv; charset=utf-8", report.FileBaseName + ".csv");
    }

    /// <inheritdoc />
    public ExportedFile ToPdf(TabularReport report, PdfExportOptions? options = null)
    {
        var letter = options?.PageSize == PdfPageSize.Letter;
        PdfFontResolver.EnsureInstalled();

        var document = new Document();
        document.Info.Title = report.Title;
        var style = document.Styles[StyleNames.Normal]!;
        style.Font.Name = "DejaVu Sans";
        style.Font.Size = 8;

        var section = document.AddSection();
        section.PageSetup.PageFormat = letter ? PageFormat.Letter : PageFormat.A4;
        section.PageSetup.Orientation = report.Columns.Count > 6 ? Orientation.Landscape : Orientation.Portrait;
        section.PageSetup.LeftMargin = section.PageSetup.RightMargin = MigraDoc.DocumentObjectModel.Unit.FromCentimeter(1.5);
        section.PageSetup.TopMargin = section.PageSetup.BottomMargin = MigraDoc.DocumentObjectModel.Unit.FromCentimeter(1.5);

        var title = section.AddParagraph(report.Title);
        title.Format.Font.Size = 14;
        title.Format.Font.Bold = true;
        title.Format.SpaceAfter = MigraDoc.DocumentObjectModel.Unit.FromPoint(6);

        foreach (var (key, value) in report.Header)
        {
            var line = section.AddParagraph();
            line.AddFormattedText(key + ": ", TextFormat.Bold);
            line.AddText(value);
        }

        foreach (var note in report.Notes ?? [])
        {
            var line = section.AddParagraph();
            line.Format.Font.Color = Colors.DarkRed;
            line.AddFormattedText("Nota: ", TextFormat.Bold);
            line.AddText(note);
        }

        section.AddParagraph().Format.SpaceAfter = MigraDoc.DocumentObjectModel.Unit.FromPoint(6);

        var table = section.AddTable();
        table.Borders.Width = 0.25;
        table.Borders.Color = Colors.Gray;
        table.Rows.LeftIndent = 0;

        var longSide = letter ? 27.94 : 29.7;
        var shortSide = letter ? 21.59 : 21.0;
        var pageWidth = section.PageSetup.Orientation == Orientation.Landscape
            ? MigraDoc.DocumentObjectModel.Unit.FromCentimeter(longSide - 3)
            : MigraDoc.DocumentObjectModel.Unit.FromCentimeter(shortSide - 3);
        var weights = report.Columns.Select(column => column.Kind is TabularColumnKind.Text ? 1.6 : 1.0).ToArray();
        var totalWeight = weights.Sum();
        for (var i = 0; i < report.Columns.Count; i++)
        {
            var column = table.AddColumn(MigraDoc.DocumentObjectModel.Unit.FromPoint(pageWidth.Point * weights[i] / totalWeight));
            column.Format.Alignment = IsNumeric(report.Columns[i]) ? ParagraphAlignment.Right : ParagraphAlignment.Left;
        }

        var header = table.AddRow();
        header.HeadingFormat = true;
        header.Shading.Color = Colors.LightGray;
        header.Format.Font.Bold = true;
        for (var i = 0; i < report.Columns.Count; i++)
        {
            header.Cells[i].AddParagraph(report.Columns[i].DisplayHeader);
        }

        foreach (var row in report.Rows)
        {
            var tableRow = table.AddRow();
            for (var i = 0; i < report.Columns.Count; i++)
            {
                tableRow.Cells[i].AddParagraph(TabularFormat.Cell(i < row.Count ? row[i] : null, report.Columns[i]));
            }
        }

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, closeStream: false);
        return new ExportedFile(stream.ToArray(), "application/pdf", report.FileBaseName + ".pdf");
    }

    private static bool IsNumeric(TabularColumn column) =>
        column.Kind is TabularColumnKind.Integer or TabularColumnKind.Decimal or TabularColumnKind.Money;

    private static string Escape(string value, char delimiter) =>
        value.AsSpan().IndexOfAny([delimiter, '"', '\r', '\n']) >= 0 || value.StartsWith(' ') || value.EndsWith(' ')
            ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : value;
}
