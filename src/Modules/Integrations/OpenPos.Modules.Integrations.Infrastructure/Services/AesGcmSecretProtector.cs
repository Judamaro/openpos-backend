// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Services;

/// <summary>Encrypts secrets with AES-256-GCM under <c>Integrations:SecretsKey</c>; the stored value is base64 of <c>nonce (12) | tag (16) | ciphertext</c>.</summary>
/// <param name="options">The module options (read on every call, so a changed key is honored).</param>
internal sealed class AesGcmSecretProtector(IOptionsMonitor<IntegrationsOptions> options) : ISecretProtector
{
    private const int NonceSize = 12;
    private const int TagSize = 16;

    /// <inheritdoc />
    public bool IsConfigured => IntegrationsOptions.ParseKey(options.CurrentValue.SecretsKey) is not null;

    /// <inheritdoc />
    public string Protect(string plaintext)
    {
        var key = RequireKey();
        var plain = Encoding.UTF8.GetBytes(plaintext);
        var output = new byte[NonceSize + TagSize + plain.Length];
        var nonce = output.AsSpan(0, NonceSize);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(key, TagSize);
        aes.Encrypt(nonce, plain, output.AsSpan(NonceSize + TagSize), output.AsSpan(NonceSize, TagSize));
        return Convert.ToBase64String(output);
    }

    /// <inheritdoc />
    public string Unprotect(string protectedValue)
    {
        var key = RequireKey();
        byte[] input;
        try
        {
            input = Convert.FromBase64String(protectedValue);
        }
        catch (FormatException exception)
        {
            throw new InvalidOperationException("The stored secret is not valid.", exception);
        }

        if (input.Length < NonceSize + TagSize)
        {
            throw new InvalidOperationException("The stored secret is not valid.");
        }

        var plain = new byte[input.Length - NonceSize - TagSize];
        try
        {
            using var aes = new AesGcm(key, TagSize);
            aes.Decrypt(input.AsSpan(0, NonceSize), input.AsSpan(NonceSize + TagSize), input.AsSpan(NonceSize, TagSize), plain);
        }
        catch (CryptographicException exception)
        {
            throw new InvalidOperationException("The stored secret cannot be decrypted with Integrations:SecretsKey (was the key changed?).", exception);
        }

        return Encoding.UTF8.GetString(plain);
    }

    private byte[] RequireKey() =>
        IntegrationsOptions.ParseKey(options.CurrentValue.SecretsKey) ?? throw new InvalidOperationException("Integrations:SecretsKey is not configured.");
}
