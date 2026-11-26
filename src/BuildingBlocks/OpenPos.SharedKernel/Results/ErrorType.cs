// SPDX-License-Identifier: AGPL-3.0-or-later
namespace OpenPos.SharedKernel.Results;

/// <summary>Category of an error; the web layer maps it to an HTTP status.</summary>
public enum ErrorType
{
    Failure = 0,
    Validation,
    BadRequest,
    Unauthorized,
    Forbidden,
    NotFound,
    Conflict,
    Gone,
    PreconditionFailed,
    PayloadTooLarge,
    Locked,
    PreconditionRequired,
    TooManyRequests,
    Unavailable,
    GatewayTimeout,
}
