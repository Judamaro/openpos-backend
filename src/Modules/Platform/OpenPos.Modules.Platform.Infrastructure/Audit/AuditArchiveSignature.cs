// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Audit;

/// <summary>Signs and checks the compressed audit archives with HMAC-SHA256.</summary>
internal static class AuditArchiveSignature
{
    /// <summary>Computes the signature of an archive file.</summary>
    /// <param name="key">The signing key.</param>
    /// <param name="content">The compressed file.</param>
    /// <returns>The HMAC-SHA256 as lowercase hexadecimal.</returns>
    public static string Sign(byte[] key, ReadOnlySpan<byte> content) => Convert.ToHexStringLower(HMACSHA256.HashData(key, content));

    /// <summary>Checks a signature in constant time.</summary>
    /// <param name="key">The signing key.</param>
    /// <param name="content">The compressed file.</param>
    /// <param name="signature">The signature to check, as hexadecimal.</param>
    /// <returns>True when the signature matches.</returns>
    public static bool Verify(byte[] key, ReadOnlySpan<byte> content, string signature) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Sign(key, content)), Encoding.ASCII.GetBytes(signature.ToLowerInvariant()));
}
