// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Domain;
using OpenPos.SharedKernel.Results;

namespace OpenPos.Modules.Identity.Domain;

/// <summary>
/// One refresh token of a login session. Every refresh creates the next row of the same <see cref="FamilyId"/> and marks the previous
/// one used; presenting a used token again means theft, and the whole family is revoked (spec CFG-03 RN-4).
/// </summary>
public sealed class AuthSession
{
    /// <summary>Refresh lifetime of terminal sessions (12 h) and of web sessions (7 d).</summary>
    public static readonly TimeSpan TerminalLifetime = TimeSpan.FromHours(12);

    public static readonly TimeSpan WebLifetime = TimeSpan.FromDays(7);

    private AuthSession()
    {
    }

    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    /// <summary>Stable id of the login session (the <c>session_id</c> claim); shared by every refresh token of the chain.</summary>
    public Guid FamilyId { get; private set; }

    public Guid? TerminalId { get; private set; }

    /// <summary>Branch and register the session works for; carried into every access token issued by refreshes.</summary>
    public Guid? BranchId { get; private set; }

    public Guid? RegisterId { get; private set; }

    public string RefreshHash { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? UsedAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public string? Ip { get; private set; }

    public string? UserAgent { get; private set; }

    public bool IsExpired(DateTimeOffset now) => ExpiresAt <= now;

    public static AuthSession Start(Guid userId, Guid? terminalId, Guid? branchId, Guid? registerId, string refreshHash, DateTimeOffset now, string? ip, string? userAgent) =>
        Create(userId, Guid.CreateVersion7(), terminalId, branchId, registerId, refreshHash, now, ip, userAgent);

    public AuthSession Next(string refreshHash, DateTimeOffset now, string? ip, string? userAgent) =>
        Create(UserId, FamilyId, TerminalId, BranchId, RegisterId, refreshHash, now, ip, userAgent);

    public static TimeSpan LifetimeFor(Guid? terminalId) => terminalId is null ? WebLifetime : TerminalLifetime;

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
            UserAgent = userAgent is { Length: > 300 } ua ? ua[..300] : userAgent,
        };
}

/// <summary>A password login attempt (user and IP lockout are computed from these rows, so they work across replicas).</summary>
public sealed class LoginAttempt
{
    private LoginAttempt()
    {
    }

    public Guid Id { get; private set; }

    public string Username { get; private set; } = string.Empty;

    public Guid? UserId { get; private set; }

    public string Ip { get; private set; } = string.Empty;

    public bool Succeeded { get; private set; }

    public DateTimeOffset AttemptedAt { get; private set; }

    public static LoginAttempt Record(string username, Guid? userId, string ip, bool succeeded, DateTimeOffset now) =>
        new() { Id = Guid.CreateVersion7(), Username = username.Length > 64 ? username[..64] : username, UserId = userId, Ip = ip, Succeeded = succeeded, AttemptedAt = now };
}

/// <summary>A PIN attempt, counted per terminal (or per acting user when no terminal is involved) for the PIN lockout.</summary>
public sealed class PinAttempt
{
    private PinAttempt()
    {
    }

    public Guid Id { get; private set; }

    /// <summary><c>t:{terminal id}</c> or <c>u:{acting user id}</c>.</summary>
    public string ScopeKey { get; private set; } = string.Empty;

    public Guid? TerminalId { get; private set; }

    public Guid? TargetUserId { get; private set; }

    public bool Succeeded { get; private set; }

    public DateTimeOffset AttemptedAt { get; private set; }

    public static string ScopeForTerminal(Guid terminalId) => $"t:{terminalId:N}";

    public static string ScopeForUser(Guid userId) => $"u:{userId:N}";

    public static PinAttempt Record(string scopeKey, Guid? terminalId, Guid? targetUserId, bool succeeded, DateTimeOffset now) =>
        new() { Id = Guid.CreateVersion7(), ScopeKey = scopeKey, TerminalId = terminalId, TargetUserId = targetUserId, Succeeded = succeeded, AttemptedAt = now };
}

/// <summary>Single-use supervisor authorization for one permission, valid 60 seconds (spec CFG-02 RN-6). Only the hash of the token is stored.</summary>
public sealed class OverrideToken
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);

    private OverrideToken()
    {
    }

    public Guid Id { get; private set; }

    public string TokenHash { get; private set; } = string.Empty;

    public string Permission { get; private set; } = string.Empty;

    public Guid GrantedBy { get; private set; }

    public Guid GrantedTo { get; private set; }

    public string? Context { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? UsedAt { get; private set; }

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

/// <summary>Password and lockout policy (single row, SEG-03).</summary>
public sealed class SecuritySettings : AggregateRoot<Guid>
{
    public static readonly Guid SingletonId = Guid.Parse("01990000-0000-7000-8000-0000000000a1");

    private SecuritySettings()
    {
    }

    public int MinLength { get; private set; } = 10;

    public int LockoutThreshold { get; private set; } = 5;

    public int LockoutWindowMinutes { get; private set; } = 15;

    public int LockoutDurationMinutes { get; private set; } = 15;

    /// <summary>TOTP is phase 2: stored, not enforced.</summary>
    public bool Require2faForAdmins { get; private set; }

    public TimeSpan LockoutWindow => TimeSpan.FromMinutes(LockoutWindowMinutes);

    public TimeSpan LockoutDuration => TimeSpan.FromMinutes(LockoutDurationMinutes);

    public static SecuritySettings CreateDefault() => new() { Id = SingletonId };

    public Result Update(int minLength, int lockoutThreshold, int lockoutWindowMinutes, int lockoutDurationMinutes, bool require2faForAdmins)
    {
        var errors = new List<FieldError>();
        if (minLength is < 10 or > 128)
        {
            errors.Add(new("min_length", "invalid", "must be between 10 and 128"));
        }

        if (lockoutThreshold is < 3 or > 20)
        {
            errors.Add(new("lockout_threshold", "invalid", "must be between 3 and 20"));
        }

        if (lockoutWindowMinutes is < 1 or > 1440)
        {
            errors.Add(new("lockout_window_minutes", "invalid", "must be between 1 and 1440"));
        }

        if (lockoutDurationMinutes is < 1 or > 1440)
        {
            errors.Add(new("lockout_duration_minutes", "invalid", "must be between 1 and 1440"));
        }

        if (errors.Count > 0)
        {
            return Error.Validation(errors);
        }

        MinLength = minLength;
        LockoutThreshold = lockoutThreshold;
        LockoutWindowMinutes = lockoutWindowMinutes;
        LockoutDurationMinutes = lockoutDurationMinutes;
        Require2faForAdmins = require2faForAdmins;
        return Result.Success();
    }
}

/// <summary>API key of a service account (API-01). The secret is shown once; only its SHA-256 hash is stored.</summary>
public sealed class ApiKey : AggregateRoot<Guid>
{
    public const string Prefix = "pos_sk_";

    private ApiKey()
    {
    }

    public string Name { get; private set; } = string.Empty;

    public Guid UserId { get; private set; }

    /// <summary>First characters of the key, safe to display: <c>pos_sk_</c> plus 8 hex digits of the id.</summary>
    public string KeyPrefix { get; private set; } = string.Empty;

    public string SecretHash { get; private set; } = string.Empty;

    /// <summary>Optional restriction: when not empty, the key only holds these permissions (intersected with its user's roles).</summary>
    public IReadOnlyList<string> Scopes { get; private set; } = [];

    public DateTimeOffset? LastUsedAt { get; private set; }

    public DateTimeOffset? ExpiresAt { get; private set; }

    public DateTimeOffset? RevokedAt { get; private set; }

    public bool IsRevoked => RevokedAt is not null;

    public bool IsExpiredAt(DateTimeOffset now) => ExpiresAt is { } expires && expires <= now;

    /// <summary>The full key as handed to the client: <c>pos_sk_&lt;id&gt;_&lt;secret&gt;</c> (id without dashes).</summary>
    public static string FormatKey(Guid id, string secret) => $"{Prefix}{id:N}_{secret}";

    /// <summary>Splits a presented key into id and secret; null when it does not have the expected shape.</summary>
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

    public static Result<ApiKey> Issue(Guid id, string name, Guid userId, string secretHash, IEnumerable<string> scopes, DateTimeOffset? expiresAt, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100)
        {
            return Error.Validation("name", "is required and at most 100 characters");
        }

        if (expiresAt is not null && expiresAt <= now)
        {
            return Error.Validation("expires_at", "must be in the future");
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

    public Result Update(string? name, IEnumerable<string>? scopes, DateTimeOffset? expiresAt, bool clearExpiry, DateTimeOffset now)
    {
        if (name is not null && (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100))
        {
            return Error.Validation("name", "is required and at most 100 characters");
        }

        if (expiresAt is not null && expiresAt <= now)
        {
            return Error.Validation("expires_at", "must be in the future");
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
    public bool Revoke(DateTimeOffset now)
    {
        if (IsRevoked)
        {
            return false;
        }

        RevokedAt = now;
        return true;
    }

    public void MarkUsed(DateTimeOffset now) => LastUsedAt = now;
}
