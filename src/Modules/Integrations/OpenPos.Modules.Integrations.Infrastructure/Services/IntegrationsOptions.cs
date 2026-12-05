// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Infrastructure.Services;

/// <summary>Options of the Integrations module, bound from the <c>Integrations</c> configuration section.</summary>
public sealed class IntegrationsOptions
{
    /// <summary>Name of the configuration section.</summary>
    public const string Section = "Integrations";

    /// <summary>Gets or sets the AES-256 key that encrypts the stored secrets, as base64 of 32 bytes. It lives outside the database.</summary>
    public string? SecretsKey { get; set; }

    /// <summary>Gets or sets a value indicating whether outbound calls may reach loopback and private networks (on-premise installations and tests).</summary>
    public bool AllowPrivateNetworks { get; set; }

    /// <summary>Gets or sets a value indicating whether <c>http://</c> URLs are accepted. Honored only in Development (and Testing).</summary>
    public bool AllowInsecureHttp { get; set; }

    /// <summary>Gets or sets how long the delivery worker sleeps when nothing is due.</summary>
    public TimeSpan DeliveryPollInterval { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>Parses a base64 AES-256 key.</summary>
    /// <param name="base64">The configured text.</param>
    /// <returns>The 32 key bytes, or null when the text is missing or not exactly 32 bytes of base64.</returns>
    public static byte[]? ParseKey(string? base64)
    {
        if (string.IsNullOrWhiteSpace(base64))
        {
            return null;
        }

        try
        {
            var key = Convert.FromBase64String(base64.Trim());
            return key.Length == 32 ? key : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
