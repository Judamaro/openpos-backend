// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Domain;

/// <summary>
/// One refresh token of a login session. Every refresh creates the next row of the same <see cref="FamilyId"/> and marks the previous
/// one used; presenting a used token again means theft, and the whole family is revoked (spec CFG-03 RN-4).
/// </summary>
public sealed class AuthSession
{
    /// <summary>Refresh lifetime of terminal sessions (12 h).</summary>
    public static readonly TimeSpan TerminalLifetime = TimeSpan.FromHours(12);

    /// <summary>Refresh lifetime of web sessions (7 d).</summary>
    public static readonly TimeSpan WebLifetime = TimeSpan.FromDays(7);

    /// <summary>Required by Entity Framework Core.</summary>
    private AuthSession()
    {
    }

    /// <summary>Gets the identifier of this refresh token row.</summary>
    public Guid Id { get; private set; }

    /// <summary>Gets the identifier of the signed-in user.</summary>
    public Guid UserId { get; private set; }

    /// <summary>Stable id of the login session (the <c>session_id</c> claim); shared by every refresh token of the chain.</summary>
    public Guid FamilyId { get; private set; }

    /// <summary>Gets the terminal the session was started on, or null for web sessions.</summary>
    public Guid? TerminalId { get; private set; }

    /// <summary>Branch and register the session works for; carried into every access token issued by refreshes.</summary>
    public Guid? BranchId { get; private set; }

    /// <summary>Gets the register the session works for, or null.</summary>
    public Guid? RegisterId { get; private set; }

    /// <summary>Gets the hash of the refresh token; the token itself is never stored.</summary>
    public string RefreshHash { get; private set; } = string.Empty;

    /// <summary>Gets the instant the token was issued.</summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Gets the instant the token expires.</summary>
    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>Gets the instant the token was exchanged for the next one, or null while unused.</summary>
    public DateTimeOffset? UsedAt { get; private set; }

    /// <summary>Gets the instant the token was revoked, or null.</summary>
    public DateTimeOffset? RevokedAt { get; private set; }

    /// <summary>Gets the IP address the token was issued to.</summary>
    public string? Ip { get; private set; }

    /// <summary>Gets the user agent the token was issued to (at most 300 characters).</summary>
    public string? UserAgent { get; private set; }

    /// <summary>Gets the refresh lifetime for a session started on a terminal or on the web.</summary>
    /// <param name="terminalId">The terminal, or null for web sessions.</param>
    /// <returns>The terminal lifetime when a terminal is given; the web lifetime otherwise.</returns>
    public static TimeSpan LifetimeFor(Guid? terminalId) => terminalId is null ? WebLifetime : TerminalLifetime;

    /// <summary>Starts a new login session (a new family).</summary>
    /// <param name="userId">The signed-in user.</param>
    /// <param name="terminalId">The terminal, or null for web sessions.</param>
    /// <param name="branchId">The branch the session works for, or null.</param>
    /// <param name="registerId">The register the session works for, or null.</param>
    /// <param name="refreshHash">The hash of the refresh token.</param>
    /// <param name="now">The current instant.</param>
    /// <param name="ip">The client IP address.</param>
    /// <param name="userAgent">The client user agent.</param>
    /// <returns>The first refresh token row of the session.</returns>
    public static AuthSession Start(Guid userId, Guid? terminalId, Guid? branchId, Guid? registerId, string refreshHash, DateTimeOffset now, string? ip, string? userAgent) =>
        Create(userId, Guid.CreateVersion7(), terminalId, branchId, registerId, refreshHash, now, ip, userAgent);

    /// <summary>Checks whether the token expired.</summary>
    /// <param name="now">The current instant.</param>
    /// <returns>True when <paramref name="now"/> is at or after the expiry.</returns>
    public bool IsExpired(DateTimeOffset now) => ExpiresAt <= now;

    /// <summary>Creates the next token of the same family.</summary>
    /// <param name="refreshHash">The hash of the new refresh token.</param>
    /// <param name="now">The current instant.</param>
    /// <param name="ip">The client IP address.</param>
    /// <param name="userAgent">The client user agent.</param>
    /// <returns>The next refresh token row.</returns>
    public AuthSession Next(string refreshHash, DateTimeOffset now, string? ip, string? userAgent) =>
        Create(UserId, FamilyId, TerminalId, BranchId, RegisterId, refreshHash, now, ip, userAgent);

    private static AuthSession Create(Guid userId, Guid familyId, Guid? terminalId, Guid? branchId, Guid? registerId, string refreshHash, DateTimeOffset now, string? ip, string? userAgent) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            UserId = userId,
            FamilyId = familyId,
            TerminalId = terminalId,
            BranchId = branchId,
            RegisterId = registerId,
            RefreshHash = refreshHash,
            CreatedAt = now,
            ExpiresAt = now + LifetimeFor(terminalId),
            Ip = ip,
            UserAgent = userAgent is { Length: > 300 } agent ? agent[..300] : userAgent,
        };
}
