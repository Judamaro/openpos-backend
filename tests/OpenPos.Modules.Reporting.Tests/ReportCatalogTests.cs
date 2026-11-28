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
}
