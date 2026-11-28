// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.Application.Abstractions.Idempotency;

/// <summary>A stored response of a request executed under an idempotency key.</summary>
/// <param name="Key">Client idempotency key.</param>
/// <param name="RequestHash">Hash of the original request.</param>
/// <param name="StatusCode">HTTP status code of the stored response.</param>
/// <param name="ResponseBody">Body of the stored response.</param>
/// <param name="CreatedAt">Instant at which the response was stored.</param>
public sealed record IdempotencyRecord(string Key, string RequestHash, int StatusCode, string ResponseBody, DateTimeOffset CreatedAt);

/// <summary>Result of looking an idempotency key up.</summary>
public enum IdempotencyOutcome
{
    /// <summary>The key was never seen; execute the request.</summary>
    New,

    /// <summary>Same key and same request: replay <see cref="IdempotencyCheck.Record"/>.</summary>
    Replay,

    /// <summary>Same key with a different request: IDEMPOTENCY_CONFLICT.</summary>
    Conflict,
}

/// <summary>Outcome of an idempotency check together with the stored record, if any.</summary>
/// <param name="Outcome">What the caller must do.</param>
/// <param name="Record">Stored record to replay; null unless the outcome is a replay.</param>
public sealed record IdempotencyCheck(IdempotencyOutcome Outcome, IdempotencyRecord? Record);

/// <summary>Persists responses of idempotent commands.</summary>
public interface IIdempotencyStore
{
    /// <summary>Looks the key up.</summary>
    /// <param name="key">Client idempotency key.</param>
    /// <param name="requestHash">Hash of the current request.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The check outcome.</returns>
    Task<IdempotencyCheck> CheckAsync(string key, string requestHash, CancellationToken cancellationToken = default);

    /// <summary>Stores the response of a first execution. A concurrent duplicate is ignored (first writer wins).</summary>
    /// <param name="key">Client idempotency key.</param>
    /// <param name="requestHash">Hash of the request.</param>
    /// <param name="statusCode">HTTP status code of the response.</param>
    /// <param name="responseBody">Body of the response.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the response was stored.</returns>
    Task SaveAsync(string key, string requestHash, int statusCode, string responseBody, CancellationToken cancellationToken = default);
}
