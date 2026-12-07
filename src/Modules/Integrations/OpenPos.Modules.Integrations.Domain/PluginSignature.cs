// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Domain;

/// <summary>
/// The signature of a manifest: base64 of an ECDSA P-256 / SHA-256 signature over the exact bytes of <c>plugin.json</c> (ADR 0016, decision 6). It
/// accepts the DER form that <c>openssl dgst -sha256 -sign key.pem plugin.json | base64</c> writes and the raw 64-byte <c>r || s</c> form.
/// </summary>
public static class PluginSignature
{
    /// <summary>Checks that a PEM text is an ECDSA P-256 public key.</summary>
    /// <param name="pem">The PEM.</param>
    /// <returns>True when it holds a usable P-256 public key.</returns>
    public static bool IsValidPublicKey(string pem)
    {
        try
        {
            // Only a single PUBLIC KEY block: ImportFromPem would also import a private key, and it ignores blocks it does not know (such as an
            // OPENSSH PRIVATE KEY), which must never be stored or returned. Nothing but whitespace may surround the block.
            var fields = PemEncoding.Find(pem);
            if (!pem.AsSpan()[fields.Label].SequenceEqual("PUBLIC KEY")
                || !pem.AsSpan(0, fields.Location.Start.Value).IsWhiteSpace()
                || !pem.AsSpan()[fields.Location.End..].IsWhiteSpace())
            {
                return false;
            }

            using var key = ECDsa.Create();
            key.ImportFromPem(pem);
            return key.ExportParameters(false).Curve.Oid.Value == "1.2.840.10045.3.1.7";
        }
        catch (Exception exception) when (exception is CryptographicException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Verifies a signature against the trusted keys of a source.</summary>
    /// <param name="manifest">The manifest bytes exactly as downloaded.</param>
    /// <param name="signatureBase64">The signature from the index.</param>
    /// <param name="trustedKeysPem">The trusted public keys, PEM.</param>
    /// <returns>True when some trusted key verifies the signature.</returns>
    public static bool Verify(ReadOnlySpan<byte> manifest, string? signatureBase64, IEnumerable<string> trustedKeysPem)
    {
        if (string.IsNullOrWhiteSpace(signatureBase64))
        {
            return false;
        }

        byte[] signature;
        try
        {
            signature = Convert.FromBase64String(signatureBase64.Trim());
        }
        catch (FormatException)
        {
            return false;
        }

        foreach (var pem in trustedKeysPem)
        {
            try
            {
                using var key = ECDsa.Create();
                key.ImportFromPem(pem);
                if (key.VerifyData(manifest, signature, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence)
                    || (signature.Length == 64 && key.VerifyData(manifest, signature, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation)))
                {
                    return true;
                }
            }
            catch (Exception exception) when (exception is CryptographicException or ArgumentException)
            {
                // A malformed key or signature never verifies; the next trusted key may.
            }
        }

        return false;
    }
}
