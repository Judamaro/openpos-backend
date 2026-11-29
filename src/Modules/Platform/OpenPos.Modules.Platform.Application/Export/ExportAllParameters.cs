// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Platform.Application.Export;

/// <summary>
/// Parameters of an <c>export-all</c> job. When a password was given, the key derived from it (PBKDF2-HMAC-SHA256, 600,000 iterations) is stored with
/// the job instead of the password; the worker erases the parameters when the job finishes. The file header carries the salt and the iterations, so
/// the recipient derives the same key from the password.
/// </summary>
/// <param name="Encrypted">Whether the ZIP is encrypted.</param>
/// <param name="Salt">The KDF salt (base64).</param>
/// <param name="Iterations">The KDF iteration count.</param>
/// <param name="Key">The derived AES-256 key (base64).</param>
public sealed record ExportAllParameters(bool Encrypted, string? Salt, int Iterations, string? Key)
{
    /// <summary>PBKDF2 iterations used for new exports.</summary>
    public const int DefaultIterations = 600_000;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    /// <summary>Parameters of a plain (unencrypted) export.</summary>
    public static ExportAllParameters Plain { get; } = new(false, null, 0, null);

    /// <summary>Derives the key from a password with a fresh random salt.</summary>
    /// <param name="password">The password.</param>
    /// <returns>The parameters.</returns>
    public static ExportAllParameters FromPassword(string password)
    {
        var salt = System.Security.Cryptography.RandomNumberGenerator.GetBytes(16);
        var key = System.Security.Cryptography.Rfc2898DeriveBytes.Pbkdf2(password, salt, DefaultIterations, System.Security.Cryptography.HashAlgorithmName.SHA256, 32);
        return new ExportAllParameters(true, Convert.ToBase64String(salt), DefaultIterations, Convert.ToBase64String(key));
    }

    /// <summary>Serializes the parameters.</summary>
    /// <returns>The JSON.</returns>
    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>Reads the parameters of a job.</summary>
    /// <param name="json">The JSON written by <see cref="ToJson"/>.</param>
    /// <returns>The parameters.</returns>
    public static ExportAllParameters FromJson(string json) => JsonSerializer.Deserialize<ExportAllParameters>(json, Json) ?? Plain;
}
