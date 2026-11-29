// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Tests;

public sealed class BackupKeyAndSecretsTests
{
    [Fact]
    public void ParseKey_WithBase64Of32Bytes_ReturnsTheKey()
    {
        var key = RandomNumberGenerator.GetBytes(32);

        Assert.Equal(key, BackupOptions.ParseKey(Convert.ToBase64String(key)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not base64!!")]
    [InlineData("AAAA")]
    public void ParseKey_WithAMissingOrMalformedKey_ReturnsNull(string? value) => Assert.Null(BackupOptions.ParseKey(value));

    [Fact]
    public void ParseKey_With16Bytes_ReturnsNull() => Assert.Null(BackupOptions.ParseKey(Convert.ToBase64String(RandomNumberGenerator.GetBytes(16))));

    [Theory]
    [InlineData("password_hash", true)]
    [InlineData("pin_hash", true)]
    [InlineData("secret_hash", true)]
    [InlineData("refresh_hash", true)]
    [InlineData("device_token_hash", true)]
    [InlineData("token_hash", true)]
    [InlineData("prev_hash", true)]
    [InlineData("request_hash", true)]
    [InlineData("hash", true)]
    [InlineData("PasswordSalt", true)]
    [InlineData("id", false)]
    [InlineData("legal_name", false)]
    [InlineData("key_prefix", false)]
    [InlineData("sha256", false)]
    [InlineData("unit_cost", false)]
    public void IsSecretColumn_ClassifiesColumnsByName(string column, bool secret) => Assert.Equal(secret, ExportAllBundleDefinition.IsSecretColumn(column));

    [Fact]
    public void Verify_WithTheRightKey_AcceptsTheSignatureAndRejectsAModifiedFile()
    {
        var key = Encoding.UTF8.GetBytes("a-signing-key-of-at-least-32-characters");
        var content = Encoding.UTF8.GetBytes("archive bytes");

        var signature = AuditArchiveSignature.Sign(key, content);

        Assert.Equal(64, signature.Length);
        Assert.True(AuditArchiveSignature.Verify(key, content, signature));
        Assert.True(AuditArchiveSignature.Verify(key, content, signature.ToUpperInvariant()));
        Assert.False(AuditArchiveSignature.Verify(key, Encoding.UTF8.GetBytes("archive bytez"), signature));
        Assert.False(AuditArchiveSignature.Verify(Encoding.UTF8.GetBytes("another-signing-key-of-at-least-32-chars"), content, signature));
    }

    [Fact]
    public void FromPassword_StoresTheDerivedKeyNeverThePassword()
    {
        var parameters = ExportAllParameters.FromPassword("correct horse battery staple");

        var json = parameters.ToJson();

        Assert.True(parameters.Encrypted);
        Assert.DoesNotContain("correct horse", json);
        Assert.Equal(32, Convert.FromBase64String(parameters.Key!).Length);
        Assert.Equal(16, Convert.FromBase64String(parameters.Salt!).Length);
        Assert.Equal(parameters.Key, ExportAllParameters.FromJson(json).Key);
        Assert.False(ExportAllParameters.Plain.Encrypted);
    }
}
