// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Infrastructure.Persistence.Repositories;

/// <summary>Database-backed attempt log behind the lockouts (<see cref="IAttemptStore" />).</summary>
/// <param name="session">The database session.</param>
internal sealed class AttemptStore(IDbSession session) : IAttemptStore
{
    /// <inheritdoc />
    public Task RecordLoginAsync(LoginAttempt attempt, CancellationToken cancellationToken) =>
        session.ExecuteAsync(
            "INSERT INTO identity.login_attempts (id, username, user_id, ip, succeeded, attempted_at) VALUES (@Id, @Username, @UserId, @Ip, @Succeeded, @at)",
            new { attempt.Id, attempt.Username, attempt.UserId, attempt.Ip, attempt.Succeeded, at = attempt.AttemptedAt.UtcDateTime },
            cancellationToken);

    /// <inheritdoc />
    public async Task<int> CountUserFailuresSinceAsync(Guid userId, DateTimeOffset since, CancellationToken cancellationToken) =>
        await session.QuerySingleOrDefaultAsync<int>(
            "SELECT count(*)::int FROM identity.login_attempts WHERE user_id = @userId AND NOT succeeded AND attempted_at > @since",
            new { userId, since = since.UtcDateTime },
            cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<DateTimeOffset>> GetIpFailuresSinceAsync(string ip, DateTimeOffset since, CancellationToken cancellationToken) =>
        ToOffsets(await session.QueryAsync<DateTime>(
            "SELECT attempted_at FROM identity.login_attempts WHERE ip = @ip AND NOT succeeded AND attempted_at > @since ORDER BY attempted_at DESC LIMIT 200",
            new { ip, since = since.UtcDateTime },
            cancellationToken));

    /// <inheritdoc />
    public Task RecordPinAsync(PinAttempt attempt, CancellationToken cancellationToken) =>
        session.ExecuteAsync(
            "INSERT INTO identity.pin_attempts (id, scope_key, terminal_id, target_user_id, succeeded, attempted_at) VALUES (@Id, @ScopeKey, @TerminalId, @TargetUserId, @Succeeded, @at)",
            new { attempt.Id, attempt.ScopeKey, attempt.TerminalId, attempt.TargetUserId, attempt.Succeeded, at = attempt.AttemptedAt.UtcDateTime },
            cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<DateTimeOffset>> GetPinFailuresSinceAsync(string scopeKey, DateTimeOffset since, CancellationToken cancellationToken) =>
        ToOffsets(await session.QueryAsync<DateTime>(
            "SELECT attempted_at FROM identity.pin_attempts WHERE scope_key = @scopeKey AND NOT succeeded AND attempted_at > @since ORDER BY attempted_at DESC LIMIT 200",
            new { scopeKey, since = since.UtcDateTime },
            cancellationToken));

    private static IReadOnlyList<DateTimeOffset> ToOffsets(IEnumerable<DateTime> values) =>
        values.Select(value => new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc))).ToList();
}
