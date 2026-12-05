// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Samples.HelloPlugin;

/// <summary>
/// Verifies what the OpenPOS core sends: <c>X-POS-Signature: v1=&lt;hex&gt;[,v1=&lt;hex&gt;]</c>, where each value is
/// <c>HMAC-SHA256(secret, timestamp + "." + body)</c> in lower-case hexadecimal and the timestamp is <c>X-POS-Timestamp</c> (Unix seconds).
/// </summary>
public static class RequestSignature
{
    /// <summary>Checks the signature of a request.</summary>
    /// <param name="secret">The signing secret of the plugin.</param>
    /// <param name="timestamp">The <c>X-POS-Timestamp</c> header.</param>
    /// <param name="signatureHeader">The <c>X-POS-Signature</c> header.</param>
    /// <param name="body">The exact request body.</param>
    /// <param name="now">The current instant.</param>
    /// <param name="tolerance">How far the timestamp may be from <paramref name="now"/>.</param>
    /// <returns>True when some signature of the header matches and the timestamp is recent.</returns>
    public static bool IsValid(string secret, string? timestamp, string? signatureHeader, string body, DateTimeOffset now, TimeSpan tolerance)
    {
        if (!long.TryParse(timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) || string.IsNullOrEmpty(signatureHeader))
        {
            return false;
        }

        if ((now - DateTimeOffset.FromUnixTimeSeconds(seconds)).Duration() > tolerance)
        {
            return false;
        }

        var expected = HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{body}"));
        foreach (var part in signatureHeader.Split(','))
        {
            var candidate = part.Trim();
            if (!candidate.StartsWith("v1=", StringComparison.Ordinal))
            {
                continue;
            }

            try
            {
                if (CryptographicOperations.FixedTimeEquals(expected, Convert.FromHexString(candidate[3..])))
                {
                    return true;
                }
            }
            catch (FormatException)
            {
                // Not hexadecimal: it cannot be a signature.
            }
        }

        return false;
    }
}
