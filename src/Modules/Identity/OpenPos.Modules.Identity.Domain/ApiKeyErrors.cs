// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Domain;

/// <summary>Catalog of the expected errors of the API key aggregate (the codes are those of Annex C of the spec).</summary>
public static class ApiKeyErrors
{
    /// <summary>The API key does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound() => Error.NotFound("API key not found");

    /// <summary>The presented key is malformed, unknown, expired or its secret does not match.</summary>
    /// <returns>API_KEY_INVALID.</returns>
    public static Error Invalid() => Error.From(ErrorCodes.ApiKeyInvalid);

    /// <summary>The presented key was revoked.</summary>
    /// <returns>API_KEY_REVOKED.</returns>
    public static Error Revoked() => Error.From(ErrorCodes.ApiKeyRevoked);

    /// <summary>The name is empty or too long.</summary>
    /// <returns>VALIDATION_FAILED on <c>name</c>.</returns>
    public static Error InvalidName() => Error.Validation("name", "is required and at most 100 characters");

    /// <summary>The expiry is not in the future.</summary>
    /// <returns>VALIDATION_FAILED on <c>expires_at</c>.</returns>
    public static Error ExpiryInPast() => Error.Validation("expires_at", "must be in the future");

    /// <summary>The owner of the key does not exist or is not active.</summary>
    /// <returns>VALIDATION_FAILED on <c>user_id</c>.</returns>
    public static Error UnknownUser() => Error.Validation("user_id", "must be an existing active user", "unknown_user");

    /// <summary>The owner of the key is not a service account.</summary>
    /// <returns>VALIDATION_FAILED on <c>user_id</c>.</returns>
    public static Error OwnerNotServiceAccount() =>
        Error.Validation("user_id", "API keys belong to service accounts; create the user with is_service_account", "not_service_account");
}
