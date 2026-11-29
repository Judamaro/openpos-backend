// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Security;

/// <summary>SHA-256 of high-entropy tokens; the server stores only the hash.</summary>
internal sealed class TokenHasher : ITokenHasher
{
    /// <inheritdoc />
    public string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    /// <inheritdoc />
    public bool Verify(string token, string expectedHash) =>
        CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(Hash(token)),
            Encoding.ASCII.GetBytes(expectedHash ?? string.Empty));
}
