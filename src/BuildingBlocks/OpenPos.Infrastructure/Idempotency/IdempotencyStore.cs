// SPDX-License-Identifier: AGPL-3.0-or-later
using OpenPos.Application.Abstractions.Idempotency;
using OpenPos.Application.Abstractions.Persistence;
using OpenPos.Infrastructure.Persistence;

namespace OpenPos.Infrastructure.Idempotency;

/// <summary><c>platform.idempotency_keys</c> backed store. Uses the session connection so it joins the current transaction.</summary>
internal sealed class IdempotencyStore(IDbSession session) : IIdempotencyStore
{
    public async Task<IdempotencyCheck> CheckAsync(string key, string requestHash, CancellationToken cancellationToken = default)
    {
        var row = await session.QuerySingleOrDefaultAsync<Row>(
            "SELECT key, request_hash AS RequestHash, status_code AS StatusCode, response_body AS ResponseBody, created_at AS CreatedAt FROM platform.idempotency_keys WHERE key = @key",
            new { key },
            cancellationToken);

        if (row is null)
        {
            return new IdempotencyCheck(IdempotencyOutcome.New, null);
        }

        var record = new IdempotencyRecord(
            row.Key,
            row.RequestHash,
            row.StatusCode,
            row.ResponseBody,
            new DateTimeOffset(DateTime.SpecifyKind(row.CreatedAt, DateTimeKind.Utc)));

        return string.Equals(row.RequestHash, requestHash, StringComparison.Ordinal)
            ? new IdempotencyCheck(IdempotencyOutcome.Replay, record)
            : new IdempotencyCheck(IdempotencyOutcome.Conflict, record);
    }

    public Task SaveAsync(string key, string requestHash, int statusCode, string responseBody, CancellationToken cancellationToken = default) =>
        session.ExecuteAsync(
            """
            INSERT INTO platform.idempotency_keys (key, request_hash, status_code, response_body, created_at)
            VALUES (@key, @requestHash, @statusCode, @responseBody, now())
            ON CONFLICT (key) DO NOTHING
            """,
            new { key, requestHash, statusCode, responseBody },
            cancellationToken);

    private sealed record Row(string Key, string RequestHash, int StatusCode, string ResponseBody, DateTime CreatedAt);
}
