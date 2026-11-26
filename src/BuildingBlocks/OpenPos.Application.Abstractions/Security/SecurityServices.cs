// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Security.Claims;

namespace OpenPos.Application.Abstractions.Security;

/// <summary>Argon2id password hashing (spec CFG-03: m=19 MiB, t=2, p=1 by default).</summary>
public interface IPasswordHasher
{
    /// <summary>Returns the PHC-encoded hash of <paramref name="secret"/>.</summary>
    string Hash(string secret);

    /// <summary>Constant-time verification.</summary>
    bool Verify(string secret, string encodedHash);

    /// <summary>True when the stored hash was produced with weaker parameters than the current configuration.</summary>
    bool NeedsRehash(string encodedHash);
}

/// <summary>SHA-256 hashing for high-entropy tokens (refresh, device, API key secrets).</summary>
public interface ITokenHasher
{
    string Hash(string token);

    bool Verify(string token, string expectedHash);
}

public interface ISecureTokenGenerator
{
    /// <summary>Random token of <paramref name="byteLength"/> bytes (default 256 bits), base64url encoded.</summary>
    string GenerateToken(int byteLength = 32);

    /// <summary>Random human-friendly code (no ambiguous characters), e.g. pairing codes.</summary>
    string GenerateCode(int length);
}

/// <summary>Data placed into the access token (spec CFG-03 RN-4).</summary>
public sealed record AccessTokenSubject(
    Guid UserId,
    Guid? BranchId,
    Guid? TerminalId,
    Guid? RegisterId,
    Guid? SessionId,
    int PermVersion,
    IReadOnlyDictionary<string, string>? AdditionalClaims = null);

public sealed record IssuedAccessToken(string Token, DateTimeOffset ExpiresAt, TimeSpan ExpiresIn);

public interface IJwtTokenService
{
    IssuedAccessToken Issue(AccessTokenSubject subject);

    /// <summary>Validates signature, issuer, audience and lifetime. Returns null when invalid.</summary>
    Task<ClaimsPrincipal?> ValidateAsync(string token, CancellationToken cancellationToken = default);
}

/// <summary>Claim type names used in access tokens.</summary>
public static class OpenPosClaims
{
    public const string Subject = "sub";
    public const string BranchId = "branch_id";
    public const string TerminalId = "terminal_id";
    public const string RegisterId = "register_id";
    public const string SessionId = "session_id";
    public const string PermVersion = "perm_version";

    /// <summary>Placeholder until the Identity module resolves permissions from the database: one claim per permission.</summary>
    public const string Permission = "perm";
}
