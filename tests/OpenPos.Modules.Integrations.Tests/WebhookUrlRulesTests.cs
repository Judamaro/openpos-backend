// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Tests;

public sealed class WebhookUrlRulesTests
{
    [Theory]
    [InlineData("https://example.com/hook")]
    [InlineData("https://example.com:8443/a/b?x=1")]
    [InlineData("https://203.0.113.5/hook")]
    public void Check_AHttpsUrl_IsAccepted(string url)
    {
        Assert.Null(WebhookUrlRules.Check(url, false, out var uri));
        Assert.NotNull(uri);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("example.com/hook")]
    [InlineData("/relative")]
    [InlineData("http://example.com/hook")]
    [InlineData("ftp://example.com/hook")]
    [InlineData("file:///etc/passwd")]
    [InlineData("https://user:pass@example.com/hook")]
    [InlineData("https://user@example.com/hook")]
    public void Check_AnUnacceptableUrl_ReturnsAReason(string? url)
    {
        Assert.NotNull(WebhookUrlRules.Check(url, false, out var uri));
        Assert.Null(uri);
    }

    [Fact]
    public void Check_AUrlOver2048Characters_IsRejected()
    {
        var url = "https://example.com/" + new string('a', WebhookLimits.MaxUrl);

        Assert.NotNull(WebhookUrlRules.Check(url, false, out _));
    }

    [Fact]
    public void Check_WithInsecureHttpAllowed_AcceptsHttpButStillNotOtherSchemes()
    {
        Assert.Null(WebhookUrlRules.Check("http://127.0.0.1:5000/hook", true, out _));
        Assert.NotNull(WebhookUrlRules.Check("ftp://example.com/hook", true, out _));
        Assert.NotNull(WebhookUrlRules.Check("http://user:pw@example.com/hook", true, out _));
    }
}
