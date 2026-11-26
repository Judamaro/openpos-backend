// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Application.Abstractions.Idempotency;

public sealed record IdempotencyRecord(string Key, string RequestHash, int StatusCode, string ResponseBody, DateTimeOffset CreatedAt);

public enum IdempotencyOutcome
{
    /// <summary>The key was never seen; execute the request.</summary>
    New,

    /// <summary>Same key and same request: replay <see cref="IdempotencyCheck.Record"/>.</summary>
    Replay,

    /// <summary>Same key with a different request: IDEMPOTENCY_CONFLICT.</summary>
    Conflict,
}

public sealed record IdempotencyCheck(IdempotencyOutcome Outcome, IdempotencyRecord? Record);

public interface IIdempotencyStore
{
    Task<IdempotencyCheck> CheckAsync(string key, string requestHash, CancellationToken cancellationToken = default);

    /// <summary>Stores the response of a first execution. A concurrent duplicate is ignored (first writer wins).</summary>
    Task SaveAsync(string key, string requestHash, int statusCode, string responseBody, CancellationToken cancellationToken = default);
}
