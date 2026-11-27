// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Text;
using OpenPos.Application.Abstractions.Reporting;
using OpenPos.Infrastructure.Reporting;

namespace OpenPos.IntegrationTests.Tests;

/// <summary>The shared CSV and PDF exporter (REP-02 RN-1 and RN-2) that every report with <c>format=csv|pdf</c> reuses.</summary>
public sealed class TabularExporterTests
{
    private static readonly TabularExporter Exporter = new();

    private static TabularReport Sample(params IReadOnlyList<object?>[] rows) => new(
        "Reporte de prueba",
        "sample",
        [
            TabularColumn.Text("Nombre"),
            TabularColumn.Integer("Cantidad"),
            TabularColumn.Money("Total", "COP", 0),
            TabularColumn.Money("Impuesto", "USD", 2),
            TabularColumn.DateTimeUtc("Fecha"),
            TabularColumn.Flag("Activo"),
        ],
        rows,
        [new("Negocio", "La Tienda"), new("Rango", "2026-11-01 a 2026-11-30")]);

    private static string[] Lines(ExportedFile file)
    {
        file.Content[..3].ShouldBe([0xEF, 0xBB, 0xBF]);
        return Encoding.UTF8.GetString(file.Content, 3, file.Content.Length - 3).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
    }

    [Fact]
    public void The_csv_is_utf8_with_bom_with_the_currency_in_money_headers()
    {
        var file = Exporter.ToCsv(Sample([ "Café", 3, 1234567.5m, 12.5m, new DateTimeOffset(2026, 11, 26, 14, 30, 0, TimeSpan.FromHours(-5)), true ]));

        file.ContentType.ShouldBe("text/csv; charset=utf-8");
        file.FileName.ShouldBe("sample.csv");
        var lines = Lines(file);
        lines[0].ShouldBe("Nombre,Cantidad,Total (COP),Impuesto (USD),Fecha,Activo");
        lines[1].ShouldBe("Café,3,1234568,12.50,2026-11-26T19:30:00Z,true");
    }

    [Fact]
    public void Decimals_use_a_dot_and_never_a_thousands_separator_whatever_the_culture()
    {
        var previous = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("es-CO");

            var lines = Lines(Exporter.ToCsv(Sample(["x", 1000000, 1000000m, 1234567.891m, null, false])));

            lines[1].ShouldBe("x,1000000,1000000,1234567.89,,false");
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Cells_with_the_delimiter_quotes_or_line_breaks_are_quoted()
    {
        var lines = Lines(Exporter.ToCsv(Sample(["Ana, \"la\" jefa", 1, 1m, 1m, null, true], ["Línea\nnueva", 2, 2m, 2m, null, false])));

        lines[1].ShouldStartWith("\"Ana, \"\"la\"\" jefa\",1,");
        string.Join("\r\n", lines).ShouldContain("\"Línea\nnueva\"");
    }

    [Fact]
    public void The_delimiter_is_configurable()
    {
        var lines = Lines(Exporter.ToCsv(Sample(["a;b", 1, 1m, 1m, null, true]), new CsvExportOptions(';')));

        lines[0].ShouldBe("Nombre;Cantidad;Total (COP);Impuesto (USD);Fecha;Activo");
        lines[1].ShouldStartWith("\"a;b\";1;");
    }

    [Fact]
    public void A_report_without_rows_still_has_its_header()
    {
        Lines(Exporter.ToCsv(Sample())).Length.ShouldBe(1);
    }

    [Fact]
    public void The_pdf_is_a_valid_document_even_with_many_rows_and_accents()
    {
        var rows = Enumerable.Range(0, 300).Select(i => (IReadOnlyList<object?>)[$"Cliente ñandú {i}", i, i * 1000m, i * 1.5m, DateTimeOffset.UtcNow, i % 2 == 0]).ToArray();

        var file = Exporter.ToPdf(Sample(rows));

        file.ContentType.ShouldBe("application/pdf");
        file.FileName.ShouldBe("sample.pdf");
        Encoding.ASCII.GetString(file.Content, 0, 5).ShouldBe("%PDF-");
        file.Content.Length.ShouldBeGreaterThan(5000);
    }
}
