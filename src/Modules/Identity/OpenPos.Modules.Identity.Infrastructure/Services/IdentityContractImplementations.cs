// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Security.Cryptography;
using System.IO.Compression;
using System.Reflection;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Application.Abstractions.Security;
using OpenPos.Infrastructure.Persistence;
using OpenPos.Modules.Identity.Application.Abstractions;
using OpenPos.Modules.Identity.Contracts;
using OpenPos.SharedKernel;
using OpenPos.SharedKernel.Results;
using OpenPos.SharedKernel.Time;

namespace OpenPos.Modules.Identity.Infrastructure.Services;

internal sealed class SessionRevocation(IDbSession session, IClock clock) : ISessionRevocation
{
    public Task<int> RevokeTerminalSessionsAsync(Guid terminalId, CancellationToken cancellationToken = default) =>
        session.ExecuteAsync(
            "UPDATE identity.auth_sessions SET revoked_at = @now WHERE terminal_id = @terminalId AND revoked_at IS NULL",
            new { terminalId, now = clock.UtcNow.UtcDateTime },
            cancellationToken);
}

internal sealed class UserDirectory(IDbSession session) : IUserDirectory
{
    public async Task<UserSummary?> GetAsync(Guid userId, CancellationToken cancellationToken = default) =>
        (await GetManyAsync([userId], cancellationToken)).GetValueOrDefault(userId);

    public async Task<IReadOnlyDictionary<Guid, UserSummary>> GetManyAsync(IEnumerable<Guid> userIds, CancellationToken cancellationToken = default)
    {
        var ids = userIds.Distinct().ToArray();
        if (ids.Length == 0)
        {
            return new Dictionary<Guid, UserSummary>();
        }

        var rows = await session.QueryAsync<Row>(
            "SELECT id, username, full_name, status FROM identity.users WHERE id = ANY(@ids)",
            new { ids },
            cancellationToken);
        return rows.ToDictionary(r => r.Id, r => new UserSummary(r.Id, r.Username, r.FullName, r.Status != "DISABLED"));
    }

    private sealed class Row
    {
        public Guid Id { get; set; }

        public string Username { get; set; } = string.Empty;

        public string FullName { get; set; } = string.Empty;

        public string Status { get; set; } = string.Empty;
    }
}

/// <summary>
/// Atomically consumes an override token (single use, 60 s, bound to one permission and to the user it was issued to):
/// one <c>UPDATE ... RETURNING</c>, so two simultaneous uses cannot both succeed.
/// </summary>
internal sealed class OverrideTokenConsumer(IDbSession session, ITokenHasher hasher, ICurrentActor actor, IClock clock) : IOverrideTokenConsumer
{
    public async Task<Result<OverrideGrant>> ConsumeAsync(string token, string permission, CancellationToken cancellationToken = default)
    {
        var now = clock.UtcNow;
        var row = actor.UserId is { } actingUser
            ? await session.QuerySingleOrDefaultAsync<Row>(
                """
                UPDATE identity.override_tokens
                   SET used_at = @now
                 WHERE token_hash = @hash AND used_at IS NULL AND expires_at > @now AND permission = @permission AND granted_to = @actingUser
                RETURNING granted_by, context::text AS context
                """,
                new { hash = hasher.Hash(token), now = now.UtcDateTime, permission, actingUser },
                cancellationToken)
            : null;

        return row is null
            ? Error.From(ErrorCodes.OverrideInvalid, detail: "The override token is invalid, expired, already used or issued for another permission")
            : new OverrideGrant(row.GrantedBy, permission, now, row.Context);
    }

    private sealed class Row
    {
        public Guid GrantedBy { get; set; }

        public string? Context { get; set; }
    }
}

/// <summary>The local list of compromised passwords: an embedded gzip text resource, one lowercase password per line, loaded once.</summary>
internal sealed class CompromisedPasswordList : ICompromisedPasswordList
{
    private readonly Lazy<HashSet<string>> _passwords = new(Load, LazyThreadSafetyMode.ExecutionAndPublication);

    public bool Contains(string password) => !string.IsNullOrEmpty(password) && _passwords.Value.Contains(password.ToLowerInvariant());

    internal int Count => _passwords.Value.Count;

    private static HashSet<string> Load()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var resource = assembly.GetManifestResourceNames().Single(n => n.EndsWith("compromised-passwords.txt.gz", StringComparison.Ordinal));
        using var gzip = new GZipStream(assembly.GetManifestResourceStream(resource)!, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip);
        var set = new HashSet<string>(StringComparer.Ordinal);
        while (reader.ReadLine() is { Length: > 0 } line)
        {
            set.Add(line);
        }

        return set;
    }
}
