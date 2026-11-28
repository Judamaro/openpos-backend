// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Tests;

/// <summary>Wrapping, columns and the command markers of the print pipeline.</summary>
public sealed class TicketLayoutTests
{
    private static IReadOnlyList<PrintOp> Lay(string rendered, int columns) => TicketLayout.Layout(PrintDocumentParser.Parse(rendered), columns);

    [Fact]
    public void Layout_WithLongText_WrapsAtWordBoundariesWithinTheColumns()
    {
        var lines = Lay("Café molido tostado especial de la finca La Esperanza 500 gramos\n", 32);

        Assert.True(lines.Count >= 2);
        Assert.All(lines, line => Assert.True(LineWrapper.VisibleLength(line.Text) <= 32));
    }

    [Fact]
    public void Layout_WithVeryLongWord_BreaksItHard()
    {
        var lines = Lay(new string('x', 70) + "\n", 32);

        Assert.Equal(3, lines.Count);
        Assert.All(lines, line => Assert.True(line.Text.Length <= 32));
    }

    [Fact]
    public void Layout_WithCenterSection_CentersTheLine()
    {
        var lines = Lay($"{PrintMarkers.CenterOn}ABCD{PrintMarkers.CenterOff}\n", 32);

        Assert.Equal(new string(' ', 14) + "ABCD", lines[0].Text);
    }

    [Fact]
    public void Layout_WithColumns_FillsTheGapBetweenLeftAndRight()
    {
        var lines = Lay($"{PrintMarkers.ColsOn}TOTAL|35.700{PrintMarkers.ColsOff}\n", 32);

        Assert.Equal("TOTAL" + new string(' ', 32 - 5 - 6) + "35.700", lines[0].Text);
    }

    [Fact]
    public void Layout_WithLongLeftColumn_WrapsAndKeepsTheRightOnTheLastLine()
    {
        var lines = Lay($"{PrintMarkers.ColsOn}Café molido tostado especial 500 g|25.000{PrintMarkers.ColsOff}\n", 32);

        Assert.True(lines.Count >= 2);
        Assert.EndsWith("25.000", lines[^1].Text);
        Assert.All(lines, line => Assert.True(line.Text.Length <= 32));
    }

    [Fact]
    public void Layout_WithRuleAndCommands_KeepsCutAndDrawerOps()
    {
        var lines = Lay($"{PrintMarkers.Rule}{PrintMarkers.Drawer}{PrintMarkers.Cut}", 48);

        Assert.Equal(new string('-', 48), lines[0].Text);
        Assert.Equal(PrintOpKind.Drawer, lines[1].Kind);
        Assert.Equal(PrintOpKind.Cut, lines[2].Kind);
    }

    [Fact]
    public void Clean_WithMarkersAndBars_RemovesThem() =>
        Assert.Equal("a/b", PrintMarkers.Clean($"a{PrintMarkers.Cut}|b"));

    [Fact]
    public void Money_WithSpanishLocale_UsesDotsForThousands()
    {
        Assert.Equal("35.700", MoneyFormatter.Money(35700m, 0, "es-CO"));
        Assert.Equal("1.234,50", MoneyFormatter.Money(1234.5m, 2, "es-CO"));
        Assert.Equal("1,234.50", MoneyFormatter.Money(1234.5m, 2, "en-US"));
        Assert.Equal("-20", MoneyFormatter.Money(-20m, 0, "es-CO"));
    }
}
