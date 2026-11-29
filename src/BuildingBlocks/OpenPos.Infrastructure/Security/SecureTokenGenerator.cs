// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Security;

/// <summary>Generates opaque URL-safe tokens and short human-typable codes from the system CSPRNG.</summary>
internal sealed class SecureTokenGenerator : ISecureTokenGenerator
{
    /// <summary>Crockford-like alphabet without 0, 1, I, O, L to avoid misreading codes.</summary>
    private const string CodeAlphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";

    /// <inheritdoc />
    public string GenerateToken(int byteLength = 32)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(byteLength, 16);
        return Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(byteLength));
    }

    /// <inheritdoc />
    public string GenerateCode(int length)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(length, 4);
        return string.Create(length, CodeAlphabet, static (span, alphabet) =>
        {
            for (var index = 0; index < span.Length; index++)
            {
                span[index] = alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];
            }
        });
    }
}
