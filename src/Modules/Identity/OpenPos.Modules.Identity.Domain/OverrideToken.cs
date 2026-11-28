// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Domain;

/// <summary>Single-use supervisor authorization for one permission, valid 60 seconds (spec CFG-02 RN-6). Only the hash of the token is stored.</summary>
public sealed class OverrideToken
{
    /// <summary>How long an override token stays valid.</summary>
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);

    /// <summary>Required by Entity Framework Core.</summary>
    private OverrideToken()
    {
    }

    /// <summary>Gets the identifier of the token.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the hash of the token.</summary>
    public string TokenHash { get; private set; } = string.Empty;

    /// <summary>Gets the permission the token authorizes.</summary>
    public string Permission { get; private set; } = string.Empty;

    /// <summary>Gets the supervisor who authorized the action.</summary>
    public Guid GrantedBy { get; private set; }

    /// <summary>Gets the user the authorization was granted to.</summary>
    public Guid GrantedTo { get; private set; }

    /// <summary>Gets a free-text context of the authorization, or null.</summary>
    public string? Context { get; private set; }

    /// <summary>Gets the instant the token was issued.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Gets the instant the token expires.</summary>
    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>Gets the instant the token was consumed, or null while unused.</summary>
    public DateTimeOffset? UsedAt { get; private set; }

    /// <summary>Issues a token.</summary>
    /// <param name="tokenHash">The hash of the token value.</param>
    /// <param name="permission">The permission it authorizes.</param>
    /// <param name="grantedBy">The supervisor.</param>
    /// <param name="grantedTo">The user who receives the authorization.</param>
    /// <param name="context">A free-text context, or null.</param>
    /// <param name="now">The current instant.</param>
    /// <returns>The token row, valid for <see cref="Lifetime"/>.</returns>
    public static OverrideToken Issue(string tokenHash, string permission, Guid grantedBy, Guid grantedTo, string? context, DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            TokenHash = tokenHash,
            Permission = permission,
            GrantedBy = grantedBy,
            GrantedTo = grantedTo,
            Context = context,
            CreatedAt = now,
            ExpiresAt = now + Lifetime,
        };
}
