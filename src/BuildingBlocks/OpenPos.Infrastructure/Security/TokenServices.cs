// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using OpenPos.Application.Abstractions.Security;

namespace OpenPos.Infrastructure.Security;

/// <summary>SHA-256 of high-entropy tokens; the server stores only the hash.</summary>
internal sealed class TokenHasher : ITokenHasher
{
    public string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    public bool Verify(string token, string expectedHash) =>
        CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(Hash(token)),
            Encoding.ASCII.GetBytes(expectedHash ?? string.Empty));
}

internal sealed class SecureTokenGenerator : ISecureTokenGenerator
{
    /// <summary>Crockford-like alphabet without 0, 1, I, O, L to avoid misreading codes.</summary>
    private const string CodeAlphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";

    public string GenerateToken(int byteLength = 32)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(byteLength, 16);
        return Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(byteLength));
    }

    public string GenerateCode(int length)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(length, 4);
        return string.Create(length, CodeAlphabet, static (span, alphabet) =>
        {
            for (var i = 0; i < span.Length; i++)
            {
                span[i] = alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
            }
        });
    }
}
