// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Tests;

/// <summary>TEMPLATE_INVALID reports the line and column of the first problem (TIC-01).</summary>
public sealed class TemplateSyntaxValidatorTests
{
    [Fact]
    public void Validate_WithDefaultTemplates_Succeeds()
    {
        foreach (var template in DefaultTemplates.All)
        {
            Assert.True(TemplateSyntaxValidator.Validate(template.Body).IsSuccess, template.Name);
        }
    }

    [Fact]
    public void Validate_WithUnclosedSection_PointsAtTheOpeningTag()
    {
        var result = TemplateSyntaxValidator.Validate("line one\n  {{#lines}}\n{{name}}\n");

        Assert.Equal("TEMPLATE_INVALID", result.Error.Code);
        Assert.Equal(2, result.Error.Extensions!["line"]);
        Assert.Equal(3, result.Error.Extensions!["column"]);
    }

    [Fact]
    public void Validate_WithMismatchedClose_PointsAtTheClosingTag()
    {
        var result = TemplateSyntaxValidator.Validate("{{#a}}\nx {{/b}}");

        Assert.Equal(2, result.Error.Extensions!["line"]);
        Assert.Equal(3, result.Error.Extensions!["column"]);
    }

    [Fact]
    public void Validate_WithUnclosedTag_PointsAtTheTag()
    {
        var result = TemplateSyntaxValidator.Validate("ok\nhello {{name");

        Assert.Equal(2, result.Error.Extensions!["line"]);
        Assert.Equal(7, result.Error.Extensions!["column"]);
    }

    [Theory]
    [InlineData("{{> partial}}")]
    [InlineData("{{=<% %>=}}")]
    [InlineData("{{}}")]
    [InlineData("{{a b}}")]
    [InlineData("")]
    public void Validate_WithLogicOrGarbage_IsRejected(string body) =>
        Assert.True(TemplateSyntaxValidator.Validate(body).IsFailure);
}
