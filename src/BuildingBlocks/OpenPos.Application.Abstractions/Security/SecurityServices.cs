// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Application.Abstractions.Security;

/// <summary>Argon2id password hashing (spec CFG-03: m=19 MiB, t=2, p=1 by default).</summary>
public interface IPasswordHasher
{
    /// <summary>Returns the PHC-encoded hash of <paramref name="secret"/>.</summary>
    /// <param name="secret">Plain-text secret.</param>
    /// <returns>The PHC-encoded hash.</returns>
    string Hash(string secret);

    /// <summary>Constant-time verification.</summary>
    /// <param name="secret">Plain-text secret.</param>
    /// <param name="encodedHash">Stored PHC-encoded hash.</param>
    /// <returns>True when the secret matches.</returns>
    bool Verify(string secret, string encodedHash);

    /// <summary>True when the stored hash was produced with weaker parameters than the current configuration.</summary>
    /// <param name="encodedHash">Stored PHC-encoded hash.</param>
    /// <returns>True when the hash should be recomputed.</returns>
    bool NeedsRehash(string encodedHash);
}

/// <summary>SHA-256 hashing for high-entropy tokens (refresh, device, API key secrets).</summary>
public interface ITokenHasher
{
    /// <summary>Hashes a token with SHA-256.</summary>
    /// <param name="token">Plain token.</param>
    /// <returns>The hash to store.</returns>
    string Hash(string token);

    /// <summary>Checks a token against a stored hash.</summary>
    /// <param name="token">Plain token presented by the client.</param>
    /// <param name="expectedHash">Stored hash.</param>
    /// <returns>True when the token matches.</returns>
    bool Verify(string token, string expectedHash);
}

/// <summary>Cryptographically secure generator of tokens and human-friendly codes.</summary>
public interface ISecureTokenGenerator
{
    /// <summary>Random token of <paramref name="byteLength"/> bytes (default 256 bits), base64url encoded.</summary>
    /// <param name="byteLength">Number of random bytes.</param>
    /// <returns>The encoded token.</returns>
    string GenerateToken(int byteLength = 32);

    /// <summary>Random human-friendly code (no ambiguous characters), e.g. pairing codes.</summary>
    /// <param name="length">Number of characters.</param>
    /// <returns>The generated code.</returns>
    string GenerateCode(int length);
}

/// <summary>Data placed into the access token (spec CFG-03 RN-4).</summary>
/// <param name="UserId">Authenticated user.</param>
/// <param name="BranchId">Branch the user works in, if any.</param>
/// <param name="TerminalId">Paired terminal, if any.</param>
/// <param name="RegisterId">Cash register, if any.</param>
/// <param name="SessionId">Cash session, if any.</param>
/// <param name="PermVersion">Permission version used to detect stale tokens.</param>
/// <param name="AdditionalClaims">Extra claims to embed, if any.</param>
public sealed record AccessTokenSubject(
    Guid UserId,
    Guid? BranchId,
    Guid? TerminalId,
    Guid? RegisterId,
    Guid? SessionId,
    int PermVersion,
    IReadOnlyDictionary<string, string>? AdditionalClaims = null);

/// <summary>A freshly issued access token.</summary>
/// <param name="Token">Serialized token.</param>
/// <param name="ExpiresAt">Absolute expiry.</param>
/// <param name="ExpiresIn">Remaining lifetime at issue time.</param>
public sealed record IssuedAccessToken(string Token, DateTimeOffset ExpiresAt, TimeSpan ExpiresIn);

/// <summary>Issues and validates access tokens.</summary>
public interface IJwtTokenService
{
    /// <summary>Issues an access token.</summary>
    /// <param name="subject">Data to embed in the token.</param>
    /// <returns>The issued token.</returns>
    IssuedAccessToken Issue(AccessTokenSubject subject);

    /// <summary>Validates signature, issuer, audience and lifetime. Returns null when invalid.</summary>
    /// <param name="token">Serialized token.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The principal, or null when the token is invalid.</returns>
    Task<ClaimsPrincipal?> ValidateAsync(string token, CancellationToken cancellationToken = default);
}

/// <summary>Claim type names used in access tokens.</summary>
public static class OpenPosClaims
{
    /// <summary>User identifier claim.</summary>
    public const string Subject = "sub";

    /// <summary>Branch identifier claim.</summary>
    public const string BranchId = "branch_id";

    /// <summary>Terminal identifier claim.</summary>
    public const string TerminalId = "terminal_id";

    /// <summary>Cash register identifier claim.</summary>
    public const string RegisterId = "register_id";

    /// <summary>Cash session identifier claim.</summary>
    public const string SessionId = "session_id";

    /// <summary>Permission version claim.</summary>
    public const string PermVersion = "perm_version";

    /// <summary>Identifier of the API key that authenticated the request (set by the API key handler of the Identity module).</summary>
    public const string ApiKeyId = "api_key_id";

    /// <summary>Placeholder until the Identity module resolves permissions from the database: one claim per permission.</summary>
    public const string Permission = "perm";
}
