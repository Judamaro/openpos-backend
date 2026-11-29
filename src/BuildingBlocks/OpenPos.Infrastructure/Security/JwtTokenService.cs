// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Infrastructure.Security;

/// <summary>
/// Issues and validates the HS256 access tokens (spec CFG-03). Claims: sub, branch_id, terminal_id, register_id,
/// session_id, perm_version. The Identity module builds sessions and refresh tokens on top of this skeleton.
/// </summary>
/// <remarks>Construction fails when the signing key is shorter than 32 bytes.</remarks>
public sealed class JwtTokenService : IJwtTokenService
{
    private readonly JwtOptions _options;
    private readonly IClock _clock;
    private readonly JsonWebTokenHandler _handler = new() { MapInboundClaims = false };
    private readonly SymmetricSecurityKey _key;

    /// <summary>Initializes the service and builds the validation parameters.</summary>
    /// <param name="options">JWT settings (issuer, audience, signing key, lifetime).</param>
    /// <param name="clock">Source of the issue and expiry times.</param>
    /// <exception cref="InvalidOperationException">The signing key is shorter than 32 bytes.</exception>
    public JwtTokenService(IOptions<JwtOptions> options, IClock clock)
    {
        _options = options.Value;
        _clock = clock;
        if (Encoding.UTF8.GetByteCount(_options.SigningKey) < 32)
        {
            throw new InvalidOperationException("Jwt:SigningKey must be at least 32 bytes (set Jwt__SigningKey).");
        }

        _key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SigningKey));
        ValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = _options.Issuer,
            ValidateAudience = true,
            ValidAudience = _options.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = _key,
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = OpenPosClaims.Subject,
        };
    }

    /// <summary>Gets the parameters shared with the ASP.NET Core JWT bearer handler.</summary>
    public TokenValidationParameters ValidationParameters { get; }

    /// <inheritdoc />
    public IssuedAccessToken Issue(AccessTokenSubject subject)
    {
        ArgumentNullException.ThrowIfNull(subject);
        var now = _clock.UtcNow;
        var lifetime = TimeSpan.FromMinutes(_options.AccessTokenMinutes);
        var expires = now + lifetime;

        var claims = new Dictionary<string, object>
        {
            [OpenPosClaims.Subject] = subject.UserId.ToString(),
            [OpenPosClaims.PermVersion] = subject.PermVersion,
            [JwtRegisteredClaimNames.Jti] = Guid.CreateVersion7().ToString(),
        };
        AddIfPresent(claims, OpenPosClaims.BranchId, subject.BranchId);
        AddIfPresent(claims, OpenPosClaims.TerminalId, subject.TerminalId);
        AddIfPresent(claims, OpenPosClaims.RegisterId, subject.RegisterId);
        AddIfPresent(claims, OpenPosClaims.SessionId, subject.SessionId);

        if (subject.AdditionalClaims is { Count: > 0 })
        {
            foreach (var (name, value) in subject.AdditionalClaims)
            {
                if (name == OpenPosClaims.Permission)
                {
                    claims[name] = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                }
                else
                {
                    claims.TryAdd(name, value);
                }
            }
        }

        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer,
            Audience = _options.Audience,
            IssuedAt = now.UtcDateTime,
            NotBefore = now.UtcDateTime,
            Expires = expires.UtcDateTime,
            SigningCredentials = new SigningCredentials(_key, SecurityAlgorithms.HmacSha256),
            Claims = claims,
        };

        return new IssuedAccessToken(_handler.CreateToken(descriptor), expires, lifetime);
    }

    /// <inheritdoc />
    public async Task<ClaimsPrincipal?> ValidateAsync(string token, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var result = await _handler.ValidateTokenAsync(token, ValidationParameters);
        return result.IsValid ? new ClaimsPrincipal(result.ClaimsIdentity) : null;
    }

    private static void AddIfPresent(Dictionary<string, object> claims, string name, Guid? value)
    {
        if (value is not null)
        {
            claims[name] = value.Value.ToString();
        }
    }
}
