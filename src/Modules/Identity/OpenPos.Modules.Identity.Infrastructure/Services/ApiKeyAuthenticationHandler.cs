// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Services;

/// <summary>
/// Authenticates <c>Authorization: Bearer pos_sk_&lt;id&gt;_&lt;secret&gt;</c> (API-01 RN-2). Only the SHA-256 of the secret is stored. The principal
/// is the key's service account; its permissions come from that user's roles like any other actor (optionally narrowed by the key's scopes).
/// A bad key leaves API_KEY_INVALID / API_KEY_REVOKED for the authorization middleware to render as 401.
/// </summary>
/// <param name="options">The options monitor of the scheme.</param>
/// <param name="logger">The logger factory.</param>
/// <param name="encoder">The URL encoder.</param>
/// <param name="session">The database session.</param>
/// <param name="hasher">Verifies the secret of the key.</param>
/// <param name="clock">The clock.</param>
internal sealed class ApiKeyAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IDbSession session,
    ITokenHasher hasher,
    IClock clock) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    private static readonly TimeSpan LastUsedGranularity = TimeSpan.FromMinutes(1);

    /// <inheritdoc />
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var header = Request.Headers.Authorization.ToString();
        if (!header.StartsWith(OpenPosAuthSchemes.ApiKeyBearerPrefix, StringComparison.Ordinal))
        {
            return AuthenticateResult.NoResult();
        }

        var parsed = ApiKey.TryParse(header["Bearer ".Length..].Trim());
        if (parsed is null)
        {
            return Fail(ApiKeyErrors.Invalid());
        }

        var row = await session.QuerySingleOrDefaultAsync<KeyRow>(
            """
            SELECT k.user_id, k.secret_hash, k.scopes, k.expires_at, k.revoked_at, k.last_used_at, u.status AS user_status
              FROM identity.api_keys k JOIN identity.users u ON u.id = k.user_id
             WHERE k.id = @id
            """,
            new { id = parsed.Value.Id },
            Context.RequestAborted);

        if (row is null || !hasher.Verify(parsed.Value.Secret, row.SecretHash))
        {
            return Fail(ApiKeyErrors.Invalid());
        }

        var now = clock.UtcNow;
        if (row.RevokedAt is not null)
        {
            return Fail(ApiKeyErrors.Revoked());
        }

        if ((row.ExpiresAt is { } expires && new DateTimeOffset(DateTime.SpecifyKind(expires, DateTimeKind.Utc)) <= now) || row.UserStatus == "DISABLED")
        {
            return Fail(ApiKeyErrors.Invalid());
        }

        if (row.LastUsedAt is not { } last || now - new DateTimeOffset(DateTime.SpecifyKind(last, DateTimeKind.Utc)) > LastUsedGranularity)
        {
            await session.ExecuteAsync(
                "UPDATE identity.api_keys SET last_used_at = @now WHERE id = @id",
                new { id = parsed.Value.Id, now = now.UtcDateTime },
                Context.RequestAborted);
        }

        var identity = new ClaimsIdentity(
            [
                new Claim(OpenPosClaims.Subject, row.UserId.ToString()),
                new Claim(ApiKeyClaims.ApiKeyId, parsed.Value.Id.ToString()),
                new Claim(ApiKeyClaims.Scopes, string.Join(' ', row.Scopes ?? [])),
            ],
            Scheme.Name,
            nameType: OpenPosClaims.Subject,
            roleType: null);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }

    private AuthenticateResult Fail(Error error)
    {
        Context.Items[AuthFailure.ItemKey] = error;
        return AuthenticateResult.Fail(error.Code);
    }

    private sealed class KeyRow
    {
        public Guid UserId { get; set; }

        public string SecretHash { get; set; } = string.Empty;

        public string[]? Scopes { get; set; }

        public DateTime? ExpiresAt { get; set; }

        public DateTime? RevokedAt { get; set; }

        public DateTime? LastUsedAt { get; set; }

        public string UserStatus { get; set; } = string.Empty;
    }
}
