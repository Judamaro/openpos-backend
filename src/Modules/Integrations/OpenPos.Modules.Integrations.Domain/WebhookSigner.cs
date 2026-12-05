// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Domain;

/// <summary>
/// Signs webhook requests: <c>v1 = hex(HMAC-SHA256(secret, timestamp + "." + body))</c>, with the secret taken as its UTF-8 text (the whole
/// <c>whsec_...</c> string) and the timestamp in Unix seconds.
/// </summary>
/// <remarks>
/// Reference example (checked by a unit test): secret <c>whsec_test_secret</c>, timestamp <c>1700000000</c> and the body
/// <c>{"id":"0190a1b2-0000-7000-8000-000000000001","type":"sale.completed","occurred_at":"2023-11-14T22:13:20.0000000Z","branch_id":null,"actor_id":null,"schema_version":1,"payload":{"sale_id":"s-1","total":"12500.0000"}}</c>
/// give <c>X-POS-Signature: v1=a5c3307227bab15418853a7758e544f3600a68efe45f1f8a3b9c56d743870eb0</c>.
/// </remarks>
public static class WebhookSigner
{
    /// <summary>Computes the signature of a request.</summary>
    /// <param name="secret">The signing secret (<c>whsec_...</c>).</param>
    /// <param name="timestamp">The <c>X-POS-Timestamp</c> value, in Unix seconds.</param>
    /// <param name="body">The exact request body.</param>
    /// <returns>The signature in lower-case hexadecimal.</returns>
    public static string Sign(string secret, long timestamp, string body)
    {
        var key = Encoding.UTF8.GetBytes(secret);
        var data = Encoding.UTF8.GetBytes($"{timestamp}.{body}");
        return Convert.ToHexStringLower(HMACSHA256.HashData(key, data));
    }

    /// <summary>Builds the <c>X-POS-Signature</c> header: <c>v1=&lt;hex&gt;</c>, followed by <c>,v1=&lt;hex&gt;</c> of the previous secret while a rotation overlaps.</summary>
    /// <param name="secret">The current signing secret.</param>
    /// <param name="previousSecret">The previous secret, or null when the rotation window is over.</param>
    /// <param name="timestamp">The <c>X-POS-Timestamp</c> value, in Unix seconds.</param>
    /// <param name="body">The exact request body.</param>
    /// <returns>The header value.</returns>
    public static string BuildHeader(string secret, string? previousSecret, long timestamp, string body)
    {
        var header = "v1=" + Sign(secret, timestamp, body);
        return previousSecret is null ? header : header + ",v1=" + Sign(previousSecret, timestamp, body);
    }

    /// <summary>Generates a signing secret: <c>whsec_</c> followed by 32 random bytes in base64url.</summary>
    /// <returns>The new secret.</returns>
    public static string GenerateSecret() => "whsec_" + System.Buffers.Text.Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
}
