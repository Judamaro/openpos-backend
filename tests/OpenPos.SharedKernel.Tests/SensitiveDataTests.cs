// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.SharedKernel.Tests;

public sealed class SensitiveDataTests
{
    [Theory]
    [InlineData("4111111111111111")]
    [InlineData("5555555555554444")]
    [InlineData("378282246310005")]
    [InlineData("4111 1111 1111 1111")]
    [InlineData("4111-1111-1111-1111")]
    public void IsValid_WithKnownCardNumber_ReturnsTrue(string pan) =>
        Assert.True(Luhn.IsValid(new string(pan.Where(char.IsAsciiDigit).ToArray())));

    [Theory]
    [InlineData("4111111111111112")]
    [InlineData("1234567890123456")]
    public void IsValid_WithOtherNumber_ReturnsFalse(string number) => Assert.False(Luhn.IsValid(number));

    [Theory]
    [InlineData("4111111111111111")]
    [InlineData("5555555555554444")]
    [InlineData("378282246310005")]
    [InlineData("pago 4111 1111 1111 1111 ok")]
    [InlineData("ref:4111-1111-1111-1111.")]
    public void ContainsPan_WithCardNumberInText_ReturnsTrue(string text) => Assert.True(SensitiveDataDetector.ContainsPan(text));

    [Theory]
    [InlineData("482913")]
    [InlineData("4111111111111112")]
    [InlineData("order 12345678")]
    [InlineData("0193a1f2-7c3e-7b10-9d2a-5f0c1e2b3a4d")]
    [InlineData("")]
    public void ContainsPan_WithNonCardText_ReturnsFalse(string text) => Assert.False(SensitiveDataDetector.ContainsPan(text));

    [Theory]
    [InlineData("4111111111111111", "1111")]
    [InlineData("5555555555554444", "4444")]
    [InlineData("378282246310005", "0005")]
    public void Redact_WithCardNumber_MasksKeepingLastFour(string pan, string last4)
    {
        var redacted = PanRedactor.Redact($"card {pan} approved");
        Assert.DoesNotContain(pan, redacted);
        Assert.Contains(last4, redacted);
        Assert.StartsWith("card ", redacted);
        Assert.EndsWith(" approved", redacted);
        Assert.False(SensitiveDataDetector.ContainsPan(redacted));
    }

    [Fact]
    public void Redact_WithSeveralCardNumbers_MasksEveryOccurrence()
    {
        var redacted = PanRedactor.Redact("a 4111 1111 1111 1111 b 5555555555554444 c 482913");
        Assert.DoesNotContain("4111", redacted);
        Assert.DoesNotContain("5555555555554444", redacted);
        Assert.Contains("482913", redacted);
    }

    [Fact]
    public void Redact_WithCleanText_ReturnsSameInstance()
    {
        const string clean = "hello 123";
        Assert.Same(clean, PanRedactor.Redact(clean));
        Assert.Null(PanRedactor.Redact(null));
    }
}
