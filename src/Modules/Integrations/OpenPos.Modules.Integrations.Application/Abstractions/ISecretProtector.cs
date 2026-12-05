// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Application.Abstractions;

/// <summary>Encrypts the secrets the module stores (webhook signing secrets, later plugin settings) with a key that lives outside the database.</summary>
public interface ISecretProtector
{
    /// <summary>Gets a value indicating whether <c>Integrations:SecretsKey</c> holds a valid key (base64 of 32 bytes).</summary>
    bool IsConfigured { get; }

    /// <summary>Encrypts a text with AES-256-GCM.</summary>
    /// <param name="plaintext">The text.</param>
    /// <returns>The encrypted value (base64 of nonce, tag and ciphertext).</returns>
    /// <exception cref="InvalidOperationException">The key is not configured.</exception>
    string Protect(string plaintext);

    /// <summary>Decrypts a value produced by <see cref="Protect"/>.</summary>
    /// <param name="protectedValue">The encrypted value.</param>
    /// <returns>The original text.</returns>
    /// <exception cref="InvalidOperationException">The key is not configured, or it is not the key that encrypted the value.</exception>
    string Unprotect(string protectedValue);
}
