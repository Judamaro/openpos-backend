// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.SharedKernel.Results;

/// <summary>Category of an error; the web layer maps it to an HTTP status.</summary>
public enum ErrorType
{
    /// <summary>Unexpected server-side failure (HTTP 500).</summary>
    Failure = 0,
    /// <summary>Semantically invalid input (HTTP 422).</summary>
    Validation,
    /// <summary>Malformed request (HTTP 400).</summary>
    BadRequest,
    /// <summary>Missing or invalid credentials (HTTP 401).</summary>
    Unauthorized,
    /// <summary>Authenticated but not allowed (HTTP 403).</summary>
    Forbidden,
    /// <summary>Resource does not exist (HTTP 404).</summary>
    NotFound,
    /// <summary>State conflict with the current resource (HTTP 409).</summary>
    Conflict,
    /// <summary>Resource no longer available (HTTP 410).</summary>
    Gone,
    /// <summary>Optimistic-concurrency precondition failed (HTTP 412).</summary>
    PreconditionFailed,
    /// <summary>Request body too large (HTTP 413).</summary>
    PayloadTooLarge,
    /// <summary>Resource or account locked (HTTP 423).</summary>
    Locked,
    /// <summary>A conditional header is required (HTTP 428).</summary>
    PreconditionRequired,
    /// <summary>Rate limit exceeded (HTTP 429).</summary>
    TooManyRequests,
    /// <summary>Dependency temporarily unavailable (HTTP 503).</summary>
    Unavailable,
    /// <summary>Upstream hook timed out (HTTP 504).</summary>
    GatewayTimeout,
}
