// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Services;

/// <summary>
/// Atomically consumes an override token (single use, 60 s, bound to one permission and to the user it was issued to):
/// one <c>UPDATE ... RETURNING</c>, so two simultaneous uses cannot both succeed.
/// </summary>
/// <param name="session">The database session.</param>
/// <param name="hasher">Hashes the presented token.</param>
/// <param name="actor">The current actor.</param>
/// <param name="clock">The clock.</param>
/// <param name="resolver">Resolves the numeric limits of the supervisor who granted the token.</param>
internal sealed class OverrideTokenConsumer(IDbSession session, ITokenHasher hasher, ICurrentActor actor, IClock clock, PermissionResolver resolver) : IOverrideTokenConsumer
{
    /// <inheritdoc />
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

        if (row is null)
        {
            return AuthErrors.OverrideTokenInvalid();
        }

        var limits = await resolver.ResolveLimitsAsync(row.GrantedBy, actor.BranchId, cancellationToken);
        return new OverrideGrant(row.GrantedBy, permission, now, row.Context, limits);
    }

    private sealed class Row
    {
        public Guid GrantedBy { get; set; }

        public string? Context { get; set; }
    }
}
