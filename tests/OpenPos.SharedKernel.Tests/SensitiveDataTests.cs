// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel.Security;

namespace OpenPos.SharedKernel.Tests;

public sealed class SensitiveDataTests
{
    [Theory]
    [InlineData("4111111111111111")]
    [InlineData("5555555555554444")]
    [InlineData("378282246310005")]
    [InlineData("4111 1111 1111 1111")]
    [InlineData("4111-1111-1111-1111")]
    public void Luhn_accepts_known_card_numbers(string pan) =>
        Luhn.IsValid(new string(pan.Where(char.IsAsciiDigit).ToArray())).ShouldBeTrue();

    [Theory]
    [InlineData("4111111111111112")]
    [InlineData("1234567890123456")]
    public void Luhn_rejects_other_numbers(string number) => Luhn.IsValid(number).ShouldBeFalse();

    [Theory]
    [InlineData("4111111111111111")]
    [InlineData("5555555555554444")]
    [InlineData("378282246310005")]
    [InlineData("pago 4111 1111 1111 1111 ok")]
    [InlineData("ref:4111-1111-1111-1111.")]
    public void Detector_finds_card_numbers_in_free_text(string text) => SensitiveDataDetector.ContainsPan(text).ShouldBeTrue();

    [Theory]
    [InlineData("482913")]
    [InlineData("4111111111111112")]
    [InlineData("order 12345678")]
    [InlineData("0193a1f2-7c3e-7b10-9d2a-5f0c1e2b3a4d")]
    [InlineData("")]
    public void Detector_ignores_everything_else(string text) => SensitiveDataDetector.ContainsPan(text).ShouldBeFalse();

    [Theory]
    [InlineData("4111111111111111", "1111")]
    [InlineData("5555555555554444", "4444")]
    [InlineData("378282246310005", "0005")]
    public void Redactor_masks_card_numbers(string pan, string last4)
    {
        var redacted = PanRedactor.Redact($"card {pan} approved");
        redacted.ShouldNotContain(pan);
        redacted.ShouldContain(last4);
        redacted.ShouldStartWith("card ");
        redacted.ShouldEndWith(" approved");
        SensitiveDataDetector.ContainsPan(redacted).ShouldBeFalse();
    }

    [Fact]
    public void Redactor_masks_every_occurrence_and_keeps_the_rest()
    {
        var redacted = PanRedactor.Redact("a 4111 1111 1111 1111 b 5555555555554444 c 482913");
        redacted.ShouldNotContain("4111");
        redacted.ShouldNotContain("5555555555554444");
        redacted.ShouldContain("482913");
    }

    [Fact]
    public void Redactor_returns_the_same_instance_when_clean()
    {
        const string clean = "hello 123";
        PanRedactor.Redact(clean).ShouldBeSameAs(clean);
        PanRedactor.Redact(null).ShouldBeNull();
    }
}
