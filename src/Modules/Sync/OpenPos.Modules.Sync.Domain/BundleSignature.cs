// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Domain;

/// <summary>
/// The signature of an offline bundle: base64 of an ECDSA P-256 / SHA-256 signature over the UTF-8 bytes of the bundle string exactly as sent
/// (ADR 0017, decision 4). The signature uses the IEEE P1363 form (<c>r || s</c>, 64 bytes), the one WebCrypto verifies; the DER form that
/// <c>openssl dgst</c> writes is accepted when verifying.
/// </summary>
public static class BundleSignature
{
    /// <summary>Checks that a PEM text is a single ECDSA P-256 <c>PRIVATE KEY</c> or <c>EC PRIVATE KEY</c> block.</summary>
    /// <param name="pem">The PEM.</param>
    /// <returns>True when it holds a usable P-256 private key.</returns>
    public static bool IsValidPrivateKey(string? pem) => TryLoadPrivateKey(pem, out var key) && Dispose(key);

    /// <summary>Signs the bundle.</summary>
    /// <param name="bundle">The bundle JSON as it will be sent.</param>
    /// <param name="privateKeyPem">The private key, PEM.</param>
    /// <returns>The base64 signature.</returns>
    /// <exception cref="CryptographicException">The key is not a valid ECDSA P-256 private key.</exception>
    public static string Sign(string bundle, string privateKeyPem)
    {
        if (!TryLoadPrivateKey(privateKeyPem, out var key))
        {
            throw new CryptographicException("The key is not an ECDSA P-256 private key in PEM.");
        }

        using (key)
        {
            return Convert.ToBase64String(key!.SignData(Encoding.UTF8.GetBytes(bundle), HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        }
    }

    /// <summary>Verifies the signature of a bundle with a public key.</summary>
    /// <param name="bundle">The bundle JSON exactly as received.</param>
    /// <param name="signatureBase64">The signature.</param>
    /// <param name="publicKeyPem">The public key, PEM (<c>PUBLIC KEY</c>).</param>
    /// <returns>True when the signature verifies.</returns>
    public static bool Verify(string bundle, string? signatureBase64, string publicKeyPem)
    {
        if (string.IsNullOrWhiteSpace(signatureBase64))
        {
            return false;
        }

        try
        {
            var signature = Convert.FromBase64String(signatureBase64.Trim());
            var data = Encoding.UTF8.GetBytes(bundle);
            using var key = ECDsa.Create();
            key.ImportFromPem(publicKeyPem);
            return key.VerifyData(data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)
                || key.VerifyData(data, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        }
        catch (Exception exception) when (exception is FormatException or CryptographicException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Derives the public key, in PEM, from the private key.</summary>
    /// <param name="privateKeyPem">The private key, PEM.</param>
    /// <returns>The <c>PUBLIC KEY</c> PEM that terminals pin.</returns>
    /// <exception cref="CryptographicException">The key is not a valid ECDSA P-256 private key.</exception>
    public static string PublicKeyPem(string privateKeyPem)
    {
        if (!TryLoadPrivateKey(privateKeyPem, out var key))
        {
            throw new CryptographicException("The key is not an ECDSA P-256 private key in PEM.");
        }

        using (key)
        {
            return key!.ExportSubjectPublicKeyInfoPem();
        }
    }

    /// <summary>Identifies a public key: the first 8 bytes of the SHA-256 of its SubjectPublicKeyInfo, in lower-case hex.</summary>
    /// <param name="publicKeyPem">The public key, PEM.</param>
    /// <returns>The 16-character key id.</returns>
    public static string KeyId(string publicKeyPem)
    {
        using var key = ECDsa.Create();
        key.ImportFromPem(publicKeyPem);
        return Convert.ToHexStringLower(SHA256.HashData(key.ExportSubjectPublicKeyInfo()).AsSpan(0, 8));
    }

    private static bool Dispose(ECDsa? key)
    {
        key?.Dispose();
        return true;
    }

    private static bool TryLoadPrivateKey(string? pem, out ECDsa? key)
    {
        key = null;
        if (string.IsNullOrWhiteSpace(pem))
        {
            return false;
        }

        try
        {
            // Only one private key block, with nothing but whitespace around it: ImportFromPem ignores other blocks it does not know.
            var fields = PemEncoding.Find(pem);
            var label = pem.AsSpan()[fields.Label];
            if ((!label.SequenceEqual("PRIVATE KEY") && !label.SequenceEqual("EC PRIVATE KEY"))
                || !pem.AsSpan(0, fields.Location.Start.Value).IsWhiteSpace()
                || !pem.AsSpan()[fields.Location.End..].IsWhiteSpace())
            {
                return false;
            }

            var candidate = ECDsa.Create();
            try
            {
                candidate.ImportFromPem(pem);
                if (candidate.ExportParameters(false).Curve.Oid.Value != "1.2.840.10045.3.1.7")
                {
                    candidate.Dispose();
                    return false;
                }

                key = candidate;
                return true;
            }
            catch
            {
                candidate.Dispose();
                throw;
            }
        }
        catch (Exception exception) when (exception is CryptographicException or ArgumentException)
        {
            return false;
        }
    }
}
