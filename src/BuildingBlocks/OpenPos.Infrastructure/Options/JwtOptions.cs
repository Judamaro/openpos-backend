// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Options;

/// <summary>Settings of the HS256 access tokens (spec CFG-03).</summary>
public sealed class JwtOptions
{
    /// <summary>Name of the configuration section that binds to these options.</summary>
    public const string Section = "Jwt";

    /// <summary>Gets or sets the <c>iss</c> claim written to, and required from, every token.</summary>
    [Required]
    public string Issuer { get; set; } = "openpos";

    /// <summary>Gets or sets the <c>aud</c> claim written to, and required from, every token.</summary>
    [Required]
    public string Audience { get; set; } = "openpos";

    /// <summary>Gets or sets the HS256 signing key, at least 32 bytes. Set through <c>Jwt__SigningKey</c>.</summary>
    [Required]
    [MinLength(32)]
    public string SigningKey { get; set; } = string.Empty;

    /// <summary>Gets or sets the lifetime of an access token, in minutes.</summary>
    [Range(1, 1440)]
    public int AccessTokenMinutes { get; set; } = 15;
}
