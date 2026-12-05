// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Tests;

public sealed class SecretProtectorTests
{
    private static readonly string Key = Convert.ToBase64String(new byte[32].Select((_, index) => (byte)index).ToArray());

    private static AesGcmSecretProtector Create(string? key) => new(new TestOptionsMonitor(new IntegrationsOptions { SecretsKey = key }));

    [Fact]
    public void Protect_ThenUnprotect_ReturnsTheOriginalText()
    {
        var protector = Create(Key);

        var stored = protector.Protect("whsec_abc");

        Assert.NotEqual("whsec_abc", stored);
        Assert.Equal("whsec_abc", protector.Unprotect(stored));
    }

    [Fact]
    public void Protect_TwiceTheSameText_GivesDifferentCiphertexts()
    {
        var protector = Create(Key);

        Assert.NotEqual(protector.Protect("same"), protector.Protect("same"));
    }

    [Fact]
    public void Unprotect_WithAnotherKey_Fails()
    {
        var stored = Create(Key).Protect("secret");
        var other = Create(Convert.ToBase64String(new byte[32]));

        Assert.Throws<InvalidOperationException>(() => other.Unprotect(stored));
    }

    [Fact]
    public void Unprotect_WithATamperedValue_Fails()
    {
        var protector = Create(Key);
        var bytes = Convert.FromBase64String(protector.Protect("secret"));
        bytes[^1] ^= 1;

        Assert.Throws<InvalidOperationException>(() => protector.Unprotect(Convert.ToBase64String(bytes)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not base64!")]
    [InlineData("AAAA")]
    public void IsConfigured_WithoutAValidKey_IsFalseAndProtectingFails(string? key)
    {
        var protector = Create(key);

        Assert.False(protector.IsConfigured);
        Assert.Throws<InvalidOperationException>(() => protector.Protect("x"));
    }

    private sealed class TestOptionsMonitor(IntegrationsOptions value) : Microsoft.Extensions.Options.IOptionsMonitor<IntegrationsOptions>
    {
        public IntegrationsOptions CurrentValue => value;

        public IntegrationsOptions Get(string? name) => value;

        public IDisposable? OnChange(Action<IntegrationsOptions, string?> listener) => null;
    }
}
