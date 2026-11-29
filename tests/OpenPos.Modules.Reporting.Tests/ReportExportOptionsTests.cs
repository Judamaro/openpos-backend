// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Reporting.Tests;

public sealed class ReportExportOptionsTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("json")]
    public void Parse_WithoutExportFormat_ReturnsNull(string? format)
    {
        var result = ReportExportOptions.Parse(format, null, null);

        Assert.True(result.IsSuccess);
        Assert.Null(result.Value);
    }

    [Fact]
    public void Parse_Csv_DefaultsToCommaAndA4()
    {
        var options = ReportExportOptions.Parse("CSV", null, null).Value!;

        Assert.Equal(ExportFormat.Csv, options.Format);
        Assert.Equal(',', options.Delimiter);
        Assert.Equal(PdfPageSize.A4, options.PageSize);
    }

    [Theory]
    [InlineData("semicolon", ';')]
    [InlineData(";", ';')]
    [InlineData("tab", '\t')]
    [InlineData("pipe", '|')]
    public void Parse_WithDelimiter_ReturnsIt(string delimiter, char expected)
    {
        Assert.Equal(expected, ReportExportOptions.Parse("csv", delimiter, null).Value!.Delimiter);
    }

    [Fact]
    public void Parse_PdfLetter_ReturnsLetter()
    {
        Assert.Equal(PdfPageSize.Letter, ReportExportOptions.Parse("pdf", null, "LETTER").Value!.PageSize);
    }

    [Theory]
    [InlineData("xml", null, null)]
    [InlineData("csv", "colon", null)]
    [InlineData("pdf", null, "legal")]
    public void Parse_WithUnknownValue_Fails(string format, string? delimiter, string? pageSize)
    {
        Assert.True(ReportExportOptions.Parse(format, delimiter, pageSize).IsFailure);
    }
}
