// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Tests;

public sealed class ReportCatalogTests
{
    [Fact]
    public void Split_WithBlanksCaseAndDuplicates_ReturnsDistinctLowerCaseNames()
    {
        Assert.Equal(["day", "cashier"], ReportCatalog.Split(" Day, cashier,,DAY "));
    }

    [Fact]
    public void Split_WithNull_ReturnsNothing()
    {
        Assert.Empty(ReportCatalog.Split(null));
    }

    [Fact]
    public void DimensionsOf_Sales_DoNotIncludeMethod()
    {
        Assert.DoesNotContain("method", ReportCatalog.DimensionsOf(ReportKind.Sales));
        Assert.Contains("method", ReportCatalog.DimensionsOf(ReportKind.Payments));
    }

    [Fact]
    public void MetricsOf_Sales_ListTheTenOfTheSpec()
    {
        Assert.Equal(
            ["sales_count", "units", "gross", "discounts", "net", "tax", "total", "avg_ticket", "voids_count", "voids_amount"],
            ReportCatalog.MetricsOf(ReportKind.Sales));
    }

    [Theory]
    [InlineData("sales_count", true)]
    [InlineData("voids_count", true)]
    [InlineData("net", false)]
    public void IsCount_ByMetric_ClassifiesCounters(string metric, bool expected)
    {
        Assert.Equal(expected, ReportCatalog.IsCount(metric));
    }

    [Fact]
    public void Margin_UsesTheSalesDimensionsAndTheSixMetricsOfTheSpec()
    {
        Assert.Equal(ReportCatalog.DimensionsOf(ReportKind.Sales), ReportCatalog.DimensionsOf(ReportKind.Margin));
        Assert.Equal(["units", "sales_count", "net", "cost", "gross_margin", "margin_pct"], ReportCatalog.MetricsOf(ReportKind.Margin));
        Assert.Equal(["category"], ReportCatalog.DefaultDimensions(ReportKind.Margin));
        Assert.Equal(["net", "cost", "gross_margin", "margin_pct"], ReportCatalog.DefaultMetrics(ReportKind.Margin));
        Assert.All(ReportCatalog.DefaultMetrics(ReportKind.Margin), metric => Assert.Contains(metric, ReportCatalog.MetricsOf(ReportKind.Margin)));
    }

    [Fact]
    public void Sales_AndPayments_KeepTheirCatalog()
    {
        Assert.Equal(["day"], ReportCatalog.DefaultDimensions(ReportKind.Sales));
        Assert.Equal(["method"], ReportCatalog.DefaultDimensions(ReportKind.Payments));
        Assert.Equal(["sales_count", "net", "total"], ReportCatalog.DefaultMetrics(ReportKind.Sales));
        Assert.Equal(["amount", "count", "refunded_amount"], ReportCatalog.MetricsOf(ReportKind.Payments));
        Assert.DoesNotContain("margin_pct", ReportCatalog.MetricsOf(ReportKind.Sales));
    }

    [Theory]
    [InlineData("margin_pct", true)]
    [InlineData("gross_margin", false)]
    [InlineData("units", false)]
    public void IsPercent_ByMetric_OnlyMarginPct(string metric, bool expected)
    {
        Assert.Equal(expected, ReportCatalog.IsPercent(metric));
    }

    [Theory]
    [InlineData("1000000", "350000", "35.00")]
    [InlineData("100000", "40000", "40.00")]
    [InlineData("3", "1", "33.33")]
    [InlineData("3", "2", "66.67")]
    [InlineData("200", "1", "0.50")]
    [InlineData("100000", "-5000", "-5.00")]
    [InlineData("-100000", "-40000", "40.00")]
    [InlineData("8", "0.005", "0.06")]
    public void MarginPercent_RoundsToTwoDecimalsAwayFromZero(string net, string margin, string expected)
    {
        Assert.Equal(expected, ReportCatalog.MarginPercent(decimal.Parse(net, System.Globalization.CultureInfo.InvariantCulture), decimal.Parse(margin, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void MarginPercent_WithZeroNet_IsNull()
    {
        Assert.Null(ReportCatalog.MarginPercent(0m, 0m));
        Assert.Null(ReportCatalog.MarginPercent(0m, 500m));
    }

    [Fact]
    public void MarginPercent_OfTotals_IsTheRatioOfTheSumsNotTheAverageOfTheRows()
    {
        // Row A: net 100, margin 50 (50.00 %); row B: net 900, margin 90 (10.00 %).
        var average = (decimal.Parse(ReportCatalog.MarginPercent(100m, 50m)!, System.Globalization.CultureInfo.InvariantCulture) + decimal.Parse(ReportCatalog.MarginPercent(900m, 90m)!, System.Globalization.CultureInfo.InvariantCulture)) / 2m;

        Assert.Equal(30m, average);
        Assert.Equal("14.00", ReportCatalog.MarginPercent(100m + 900m, 50m + 90m));
    }
}
