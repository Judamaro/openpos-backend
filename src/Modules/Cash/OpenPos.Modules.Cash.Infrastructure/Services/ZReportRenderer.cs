// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Infrastructure.Services;

/// <summary>Renders the Z report (CAJ-02 RN-7) as an A4 PDF with MigraDoc. TIC-01 RN-7 reuses the same data for thermal printing.</summary>
internal sealed class ZReportRenderer : IZReportRenderer
{
    public ExportedFile ToPdf(ZReportDto report)
    {
        PdfFontResolver.EnsureInstalled();

        string Money(decimal value) => value.ToString("N" + Math.Clamp(report.CurrencyMinorUnits, 0, 4), CultureInfo.InvariantCulture);
        string Local(DateTimeOffset? value) => value is null
            ? "-"
            : TimeZoneInfo.ConvertTime(value.Value, TimeZoneInfo.FindSystemTimeZoneById(report.Timezone)).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

        var document = new Document();
        document.Info.Title = $"Reporte Z {report.Session.Number}";
        var normal = document.Styles[StyleNames.Normal]!;
        normal.Font.Name = "DejaVu Sans";
        normal.Font.Size = 9;

        var section = document.AddSection();
        section.PageSetup.PageFormat = PageFormat.A4;
        section.PageSetup.LeftMargin = section.PageSetup.RightMargin = MigraDoc.DocumentObjectModel.Unit.FromCentimeter(1.8);
        section.PageSetup.TopMargin = section.PageSetup.BottomMargin = MigraDoc.DocumentObjectModel.Unit.FromCentimeter(1.5);

        var business = report.Business;
        Paragraph(section, business.TradeName ?? business.LegalName, 14, bold: true, center: true);
        if (business.TradeName is not null)
        {
            Paragraph(section, business.LegalName, 9, center: true);
        }

        Paragraph(section, $"NIT {business.TaxId}", 9, center: true);
        if (!string.IsNullOrWhiteSpace(business.Address) || !string.IsNullOrWhiteSpace(business.City))
        {
            Paragraph(section, string.Join(" - ", new[] { business.Address, business.City }.Where(item => !string.IsNullOrWhiteSpace(item))), 9, center: true);
        }

        Paragraph(section, $"REPORTE Z - SESIÓN {report.Session.Number}", 12, bold: true, center: true, spaceBefore: 8, spaceAfter: 6);

        var s = report.Session;
        Pairs(
            section,
            ("Caja", s.RegisterName ?? s.RegisterId.ToString()),
            ("Sucursal", s.BranchName ?? s.BranchId.ToString()),
            ("Apertura", $"{Local(s.OpenedAt)} ({report.Timezone})"),
            ("Cierre", Local(s.ClosedAt)),
            ("Abrió", s.OpenedByName ?? s.OpenedBy.ToString()),
            ("Cerró", s.ClosedByName ?? "-"),
            ("Autorizó", s.ApprovedByName ?? "-"),
            ("Generado", Local(report.GeneratedAt)));

        Heading(section, "Efectivo");
        var c = report.Cash;
        Pairs(
            section,
            ("Fondo inicial", Money(c.OpeningFloat)),
            ("Ventas en efectivo (neto de cambio)", Money(c.CashSales)),
            ("Abonos de clientes en efectivo", Money(c.CustomerCreditPayments)),
            ("Ingresos", Money(c.MovementsIn)),
            ("Retiros", Money(c.MovementsOut)),
            ("Reembolsos en efectivo", Money(c.CashRefunds)),
            ("Efectivo esperado", Money(c.ExpectedCash)),
            ("Efectivo contado", Money(c.CountedCash)),
            ("Diferencia", $"{Money(c.CashDifference)}{(c.OutOfTolerance ? " (fuera de tolerancia)" : string.Empty)}"),
            ("Retiro a bóveda al cierre", Money(c.VaultDrop)),
            ("Fondo que queda", Money(c.FloatLeft)));
        if (!string.IsNullOrWhiteSpace(s.ClosingNote))
        {
            Pairs(section, ("Observación", s.ClosingNote));
        }

        Heading(section, "Totales por método de pago");
        Grid(
            section,
            ["Método", "Esperado", "Declarado", "Diferencia"],
            [.. report.Methods.Select(method => (IReadOnlyList<string>)[method.Name, method.ExpectedAmount is { } e ? Money(e) : "-", method.CountedAmount is { } d ? Money(d) : "-", method.Difference is { } f ? Money(f) : "-"])],
            [5, 3.7, 3.7, 3.7]);

        var sales = report.Sales;
        Heading(section, "Ventas");
        Pairs(
            section,
            ("Ventas", sales.SalesCount.ToString(CultureInfo.InvariantCulture)),
            ("Total vendido", Money(sales.GrossTotal)),
            ("Descuentos", Money(sales.DiscountsTotal)),
            ("Anulaciones", $"{sales.VoidsCount} ({Money(sales.VoidsAmount)})"),
            ("Tiquetes", sales.FirstTicketNumber is null ? "-" : $"{sales.FirstTicketNumber} a {sales.LastTicketNumber}"));
        if (sales.Taxes.Count > 0)
        {
            Grid(
                section,
                ["Impuesto", "Tarifa %", "Base", "Impuesto"],
                [.. sales.Taxes.Select(taxe => (IReadOnlyList<string>)[taxe.Name, (taxe.Rate * 100m).ToString("0.##", CultureInfo.InvariantCulture), Money(taxe.TaxableBase), Money(taxe.TaxAmount)])],
                [5, 2.5, 4.4, 4.4]);
        }

        if (sales.SoldByCashier.Count > 1)
        {
            Grid(
                section,
                ["Cajero", "Ventas", "Total"],
                [.. sales.SoldByCashier.Select(item => (IReadOnlyList<string>)[item.Name ?? item.CashierId.ToString(), item.SalesCount.ToString(CultureInfo.InvariantCulture), Money(item.Amount)])],
                [8, 3, 5]);
        }

        Heading(section, "Movimientos de caja");
        if (report.Movements.Count == 0)
        {
            Paragraph(section, "Sin movimientos.", 9);
        }
        else
        {
            Grid(
                section,
                ["#", "Tipo", "Motivo", "Monto", "Nota"],
                [.. report.Movements.Select(movement => (IReadOnlyList<string>)[movement.Number.ToString(CultureInfo.InvariantCulture), movement.Type == Domain.MovementType.In ? "Ingreso" : "Retiro", movement.ReasonCode, Money(movement.Amount), (movement.Reversed ? "[revertido] " : string.Empty) + movement.Note])],
                [1, 2, 3.5, 3, 7.4]);
        }

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var stream = new MemoryStream();
        renderer.PdfDocument.Save(stream, closeStream: false);
        return new ExportedFile(stream.ToArray(), "application/pdf", $"z-report-{report.Session.Number}.pdf");
    }

    private static void Paragraph(Section section, string text, double size, bool bold = false, bool center = false, double spaceBefore = 0, double spaceAfter = 2)
    {
        var p = section.AddParagraph(text);
        p.Format.Font.Size = size;
        p.Format.Font.Bold = bold;
        p.Format.Alignment = center ? ParagraphAlignment.Center : ParagraphAlignment.Left;
        p.Format.SpaceBefore = MigraDoc.DocumentObjectModel.Unit.FromPoint(spaceBefore);
        p.Format.SpaceAfter = MigraDoc.DocumentObjectModel.Unit.FromPoint(spaceAfter);
    }

    private static void Heading(Section section, string text)
    {
        var p = section.AddParagraph(text);
        p.Format.Font.Size = 11;
        p.Format.Font.Bold = true;
        p.Format.SpaceBefore = MigraDoc.DocumentObjectModel.Unit.FromPoint(10);
        p.Format.SpaceAfter = MigraDoc.DocumentObjectModel.Unit.FromPoint(3);
        p.Format.Borders.Bottom.Width = 0.5;
    }

    private static void Pairs(Section section, params (string Label, string Value)[] pairs)
    {
        var table = section.AddTable();
        table.AddColumn(MigraDoc.DocumentObjectModel.Unit.FromCentimeter(8));
        table.AddColumn(MigraDoc.DocumentObjectModel.Unit.FromCentimeter(9.4));
        foreach (var (label, value) in pairs)
        {
            var row = table.AddRow();
            row.Cells[0].AddParagraph(label).Format.Font.Bold = true;
            row.Cells[1].AddParagraph(value);
        }
    }

    private static void Grid(Section section, string[] headers, IReadOnlyList<IReadOnlyList<string>> rows, double[] widthsCm)
    {
        var table = section.AddTable();
        table.Borders.Width = 0.25;
        table.Borders.Color = Colors.Gray;
        for (var i = 0; i < headers.Length; i++)
        {
            var column = table.AddColumn(MigraDoc.DocumentObjectModel.Unit.FromCentimeter(widthsCm[i]));
            column.Format.Alignment = i == 0 ? ParagraphAlignment.Left : ParagraphAlignment.Right;
        }

        var header = table.AddRow();
        header.HeadingFormat = true;
        header.Shading.Color = Colors.LightGray;
        header.Format.Font.Bold = true;
        for (var i = 0; i < headers.Length; i++)
        {
            header.Cells[i].AddParagraph(headers[i]);
        }

        foreach (var values in rows)
        {
            var row = table.AddRow();
            for (var i = 0; i < headers.Length; i++)
            {
                row.Cells[i].AddParagraph(values[i]);
            }
        }
    }
}
