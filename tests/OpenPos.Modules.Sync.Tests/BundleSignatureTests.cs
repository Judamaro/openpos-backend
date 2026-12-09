// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Tests;

public sealed class BundleSignatureTests
{
    private const string Bundle = "{\"terminal_id\":\"0194f0c0-0000-7000-8000-000000000001\",\"users\":[]}";

    private static string NewPrivateKey() => ECDsa.Create(ECCurve.NamedCurves.nistP256).ExportPkcs8PrivateKeyPem();

    [Fact]
    public void Sign_TheBundle_VerifiesWithThePublicKeyDerivedFromThePrivateKey()
    {
        var privateKey = NewPrivateKey();

        var signature = BundleSignature.Sign(Bundle, privateKey);

        Assert.True(BundleSignature.Verify(Bundle, signature, BundleSignature.PublicKeyPem(privateKey)));
        Assert.Equal(64, Convert.FromBase64String(signature).Length);
    }

    [Fact]
    public void Verify_ABundleChangedByOneByte_Fails()
    {
        var privateKey = NewPrivateKey();
        var signature = BundleSignature.Sign(Bundle, privateKey);

        Assert.False(BundleSignature.Verify(Bundle.Replace("users", "usera", StringComparison.Ordinal), signature, BundleSignature.PublicKeyPem(privateKey)));
        Assert.False(BundleSignature.Verify(Bundle + " ", signature, BundleSignature.PublicKeyPem(privateKey)));
    }

    [Fact]
    public void Verify_WithAnotherKeyOrAMalformedSignature_Fails()
    {
        var signature = BundleSignature.Sign(Bundle, NewPrivateKey());
        var other = BundleSignature.PublicKeyPem(NewPrivateKey());

        Assert.False(BundleSignature.Verify(Bundle, signature, other));
        Assert.False(BundleSignature.Verify(Bundle, "not base64 !!", other));
        Assert.False(BundleSignature.Verify(Bundle, string.Empty, other));
        Assert.False(BundleSignature.Verify(Bundle, null, other));
        Assert.False(BundleSignature.Verify(Bundle, signature, "not a pem"));
    }

    [Fact]
    public void Verify_ADerSignatureWrittenByOpenssl_IsAccepted()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var der = Convert.ToBase64String(key.SignData(Encoding.UTF8.GetBytes(Bundle), HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence));

        Assert.True(BundleSignature.Verify(Bundle, der, key.ExportSubjectPublicKeyInfoPem()));
    }

    [Fact]
    public void Verify_CoversTheUtf8BytesOfTheString_NotItsParsedContent()
    {
        var privateKey = NewPrivateKey();
        const string Accents = "{\"name\":\"Cafetería Ñandú\"}";
        var signature = BundleSignature.Sign(Accents, privateKey);

        Assert.True(BundleSignature.Verify(Accents, signature, BundleSignature.PublicKeyPem(privateKey)));
        Assert.False(BundleSignature.Verify("{ \"name\": \"Cafetería Ñandú\" }", signature, BundleSignature.PublicKeyPem(privateKey)));
    }

    [Fact]
    public void IsValidPrivateKey_AcceptsPkcs8AndSec1P256Keys()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);

        Assert.True(BundleSignature.IsValidPrivateKey(key.ExportPkcs8PrivateKeyPem()));
        Assert.True(BundleSignature.IsValidPrivateKey(key.ExportECPrivateKeyPem()));
    }

    [Fact]
    public void IsValidPrivateKey_RejectsMissingPublicOtherCurveAndEncryptedKeys()
    {
        using var p256 = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        var encrypted = p256.ExportEncryptedPkcs8PrivateKeyPem("secret", new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 1000));

        Assert.False(BundleSignature.IsValidPrivateKey(null));
        Assert.False(BundleSignature.IsValidPrivateKey("   "));
        Assert.False(BundleSignature.IsValidPrivateKey("not a pem"));
        Assert.False(BundleSignature.IsValidPrivateKey(p256.ExportSubjectPublicKeyInfoPem()));
        Assert.False(BundleSignature.IsValidPrivateKey(p384.ExportPkcs8PrivateKeyPem()));
        Assert.False(BundleSignature.IsValidPrivateKey(encrypted));
        Assert.False(BundleSignature.IsValidPrivateKey(p256.ExportPkcs8PrivateKeyPem() + p256.ExportSubjectPublicKeyInfoPem()));
    }

    [Fact]
    public void Sign_WithAnInvalidKey_Throws()
    {
        Assert.Throws<CryptographicException>(() => BundleSignature.Sign(Bundle, "nope"));
        Assert.Throws<CryptographicException>(() => BundleSignature.PublicKeyPem("nope"));
    }

    [Fact]
    public void KeyId_IsStablePerKeyAndDiffersBetweenKeys()
    {
        var first = BundleSignature.PublicKeyPem(NewPrivateKey());
        var second = BundleSignature.PublicKeyPem(NewPrivateKey());

        Assert.Equal(16, BundleSignature.KeyId(first).Length);
        Assert.Equal(BundleSignature.KeyId(first), BundleSignature.KeyId(first));
        Assert.NotEqual(BundleSignature.KeyId(first), BundleSignature.KeyId(second));
    }
}
