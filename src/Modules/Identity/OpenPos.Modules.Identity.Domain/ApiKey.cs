// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Domain;

/// <summary>API key of a service account (API-01). The secret is shown once; only its SHA-256 hash is stored.</summary>
public sealed class ApiKey : AggregateRoot<Guid>
{
    /// <summary>Prefix of every API key.</summary>
    public const string Prefix = "pos_sk_";

    /// <summary>Required by Entity Framework Core.</summary>
    private ApiKey()
    {
    }

    /// <summary>Gets the display name of the key.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Gets the service account the key belongs to.</summary>
    public Guid UserId { get; private set; }

    /// <summary>First characters of the key, safe to display: <c>pos_sk_</c> plus 8 hex digits of the id.</summary>
    public string KeyPrefix { get; private set; } = string.Empty;

    /// <summary>Gets the SHA-256 hash of the secret.</summary>
    public string SecretHash { get; private set; } = string.Empty;

    /// <summary>Optional restriction: when not empty, the key only holds these permissions (intersected with its user's roles).</summary>
    public IReadOnlyList<string> Scopes { get; private set; } = [];

    /// <summary>Gets the instant the key was last used, or null.</summary>
    public DateTimeOffset? LastUsedAt { get; private set; }

    /// <summary>Gets the instant the key expires, or null for no expiry.</summary>
    public DateTimeOffset? ExpiresAt { get; private set; }

    /// <summary>Gets the instant the key was revoked, or null.</summary>
    public DateTimeOffset? RevokedAt { get; private set; }

    /// <summary>Gets a value indicating whether the key was revoked.</summary>
    public bool IsRevoked => RevokedAt is not null;

    /// <summary>Checks whether the key is expired at an instant.</summary>
    /// <param name="now">The instant to check.</param>
    /// <returns>True when the key has an expiry that is not after <paramref name="now"/>.</returns>
    public bool IsExpiredAt(DateTimeOffset now) => ExpiresAt is { } expires && expires <= now;

    /// <summary>The full key as handed to the client: <c>pos_sk_&lt;id&gt;_&lt;secret&gt;</c> (id without dashes).</summary>
    /// <param name="id">The key identifier.</param>
    /// <param name="secret">The secret.</param>
    /// <returns>The key string.</returns>
    public static string FormatKey(Guid id, string secret) => $"{Prefix}{id:N}_{secret}";

    /// <summary>Splits a presented key into id and secret; null when it does not have the expected shape.</summary>
    /// <param name="key">The presented key.</param>
    /// <returns>The id and secret, or null.</returns>
    public static (Guid Id, string Secret)? TryParse(string? key)
    {
        if (key is null || !key.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }

        var rest = key[Prefix.Length..];
        if (rest.Length < 34 || rest[32] != '_' || !Guid.TryParseExact(rest[..32], "N", out var id))
        {
            return null;
        }

        var secret = rest[33..];
        return secret.Length == 0 ? null : (id, secret);
    }

    /// <summary>Issues a key after validating its name and expiry.</summary>
    /// <param name="id">The key identifier.</param>
    /// <param name="name">The display name.</param>
    /// <param name="userId">The service account that owns the key.</param>
    /// <param name="secretHash">The SHA-256 hash of the secret.</param>
    /// <param name="scopes">The permission codes the key is restricted to; empty for no restriction.</param>
    /// <param name="expiresAt">The expiry, or null.</param>
    /// <param name="now">The current instant.</param>
    /// <returns>The key, or a validation error.</returns>
    public static Result<ApiKey> Issue(Guid id, string name, Guid userId, string secretHash, IEnumerable<string> scopes, DateTimeOffset? expiresAt, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100)
        {
            return ApiKeyErrors.InvalidName();
        }

        if (expiresAt is not null && expiresAt <= now)
        {
            return ApiKeyErrors.ExpiryInPast();
        }

        return new ApiKey
        {
            Id = id,
            Name = name.Trim(),
            UserId = userId,
            KeyPrefix = $"{Prefix}{id:N}"[..(Prefix.Length + 8)],
            SecretHash = secretHash,
            Scopes = scopes.Distinct(StringComparer.Ordinal).Order().ToList(),
            ExpiresAt = expiresAt,
        };
    }

    /// <summary>Updates the key; null arguments keep the current value.</summary>
    /// <param name="name">The new name, or null.</param>
    /// <param name="scopes">The new scopes, or null.</param>
    /// <param name="expiresAt">The new expiry, or null.</param>
    /// <param name="clearExpiry">Whether to remove the expiry (wins over <paramref name="expiresAt"/>).</param>
    /// <param name="now">The current instant.</param>
    /// <returns>Success, or a validation error.</returns>
    public Result Update(string? name, IEnumerable<string>? scopes, DateTimeOffset? expiresAt, bool clearExpiry, DateTimeOffset now)
    {
        if (name is not null && (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100))
        {
            return ApiKeyErrors.InvalidName();
        }

        if (expiresAt is not null && expiresAt <= now)
        {
            return ApiKeyErrors.ExpiryInPast();
        }

        if (name is not null)
        {
            Name = name.Trim();
        }

        if (scopes is not null)
        {
            Scopes = scopes.Distinct(StringComparer.Ordinal).Order().ToList();
        }

        if (clearExpiry)
        {
            ExpiresAt = null;
        }
        else if (expiresAt is not null)
        {
            ExpiresAt = expiresAt;
        }

        return Result.Success();
    }

    /// <summary>Revokes the key. Idempotent: returns false when it was already revoked.</summary>
    /// <param name="now">The instant of the revocation.</param>
    /// <returns>True when the key was revoked by this call.</returns>
    public bool Revoke(DateTimeOffset now)
    {
        if (IsRevoked)
        {
            return false;
        }

        RevokedAt = now;
        return true;
    }

    /// <summary>Records that the key authenticated a request.</summary>
    /// <param name="now">The instant of the use.</param>
    public void MarkUsed(DateTimeOffset now) => LastUsedAt = now;
}
