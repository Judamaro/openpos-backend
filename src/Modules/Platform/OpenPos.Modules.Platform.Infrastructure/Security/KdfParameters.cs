// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Infrastructure.Security;

/// <summary>Key derivation parameters recorded in the header of a password-protected file: PBKDF2-HMAC-SHA256.</summary>
/// <param name="Iterations">The iteration count.</param>
/// <param name="Salt">The 16-byte salt.</param>
internal sealed record KdfParameters(int Iterations, byte[] Salt)
{
    /// <summary>Derives the 32-byte AES key from a password.</summary>
    /// <param name="password">The password.</param>
    /// <returns>The key.</returns>
    public byte[] DeriveKey(string password) => Rfc2898DeriveBytes.Pbkdf2(password, Salt, Iterations, HashAlgorithmName.SHA256, 32);
}
