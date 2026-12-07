// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Tests;

public sealed class PluginSignatureTests
{
    private static readonly byte[] Manifest = Encoding.UTF8.GetBytes("{\"id\":\"co.example.plugin\",\"version\":\"1.0.0\"}");

    private static (string Pem, ECDsa Key) NewKey()
    {
        var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return (key.ExportSubjectPublicKeyInfoPem(), key);
    }

    private static string Sign(ECDsa key, byte[] data, DSASignatureFormat format = DSASignatureFormat.Rfc3279DerSequence) =>
        Convert.ToBase64String(key.SignData(data, HashAlgorithmName.SHA256, format));

    [Fact]
    public void IsValidPublicKey_AP256PublicKey_IsAccepted()
    {
        Assert.True(PluginSignature.IsValidPublicKey(NewKey().Pem));
    }

    [Fact]
    public void IsValidPublicKey_PrivateKeys_AreRejected()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var encrypted = key.ExportEncryptedPkcs8PrivateKeyPem("secret", new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 1000));

        Assert.False(PluginSignature.IsValidPublicKey(key.ExportECPrivateKeyPem()));
        Assert.False(PluginSignature.IsValidPublicKey(key.ExportPkcs8PrivateKeyPem()));
        Assert.False(PluginSignature.IsValidPublicKey(encrypted));
        Assert.False(PluginSignature.IsValidPublicKey("not a pem"));
    }

    [Fact]
    public void IsValidPublicKey_APublicKeyWithOtherContentAround_IsRejected()
    {
        var (pem, _) = NewKey();
        const string OpenSsh = "-----BEGIN OPENSSH PRIVATE KEY-----\nb3BlbnNzaC1rZXktdjEAAAAABG5vbmUAAAAEbm9uZQ==\n-----END OPENSSH PRIVATE KEY-----\n";

        Assert.True(PluginSignature.IsValidPublicKey("\n  " + pem + "\n\n  \t"));
        Assert.False(PluginSignature.IsValidPublicKey(pem + "\n" + OpenSsh));
        Assert.False(PluginSignature.IsValidPublicKey(pem + "\ntrailing text"));
        Assert.False(PluginSignature.IsValidPublicKey("leading text\n" + pem));
    }

    [Fact]
    public void Verify_ASignatureOfATrustedKey_Succeeds()
    {
        var (pem, key) = NewKey();

        Assert.True(PluginSignature.Verify(Manifest, Sign(key, Manifest), [pem]));
    }

    [Fact]
    public void Verify_TheRawP1363Form_Succeeds()
    {
        var (pem, key) = NewKey();

        Assert.True(PluginSignature.Verify(Manifest, Sign(key, Manifest, DSASignatureFormat.IeeeP1363FixedFieldConcatenation), [pem]));
    }

    [Fact]
    public void Verify_ATamperedManifest_Fails()
    {
        var (pem, key) = NewKey();
        var signature = Sign(key, Manifest);
        var tampered = Encoding.UTF8.GetBytes("{\"id\":\"co.example.plugin\",\"version\":\"1.0.1\"}");

        Assert.False(PluginSignature.Verify(tampered, signature, [pem]));
        Assert.False(PluginSignature.Verify([.. Manifest, (byte)' '], signature, [pem]));
    }

    [Fact]
    public void Verify_AnUntrustedKey_Fails()
    {
        var (_, signer) = NewKey();
        var (trusted, _) = NewKey();

        Assert.False(PluginSignature.Verify(Manifest, Sign(signer, Manifest), [trusted]));
    }

    [Fact]
    public void Verify_AnyOfSeveralTrustedKeys_Succeeds()
    {
        var (pem, key) = NewKey();
        var (other, _) = NewKey();

        Assert.True(PluginSignature.Verify(Manifest, Sign(key, Manifest), [other, "not a pem", pem]));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not base64!")]
    [InlineData("AAAA")]
    public void Verify_AMalformedSignature_Fails(string? signature)
    {
        var (pem, _) = NewKey();

        Assert.False(PluginSignature.Verify(Manifest, signature, [pem]));
    }

    [Fact]
    public void IsValidPublicKey_AcceptsP256AndRejectsTheRest()
    {
        var (pem, _) = NewKey();
        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        using var rsa = RSA.Create(2048);

        Assert.True(PluginSignature.IsValidPublicKey(pem));
        Assert.False(PluginSignature.IsValidPublicKey(p384.ExportSubjectPublicKeyInfoPem()));
        Assert.False(PluginSignature.IsValidPublicKey(rsa.ExportSubjectPublicKeyInfoPem()));
        Assert.False(PluginSignature.IsValidPublicKey("garbage"));
    }

    [Fact]
    public void TheSampleManifest_VerifiesWithItsTestKey()
    {
        var folder = SampleFolder();
        var manifest = File.ReadAllBytes(Path.Combine(folder, "plugin.json"));
        var signature = File.ReadAllText(Path.Combine(folder, "plugin.json.sig")).Trim();
        var pem = File.ReadAllText(Path.Combine(folder, "test-keys", "hello-plugin-test.pub.pem"));

        Assert.True(PluginSignature.Verify(manifest, signature, [pem]));
        Assert.True(PluginManifestParser.Parse(manifest).IsSuccess);
    }

    /// <summary>Finds <c>samples/hello-plugin</c> from the folder the tests run in.</summary>
    internal static string SampleFolder()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "samples", "hello-plugin");
            if (File.Exists(Path.Combine(candidate, "plugin.json")))
            {
                return candidate;
            }
        }

        throw new DirectoryNotFoundException("samples/hello-plugin was not found above " + AppContext.BaseDirectory);
    }
}
