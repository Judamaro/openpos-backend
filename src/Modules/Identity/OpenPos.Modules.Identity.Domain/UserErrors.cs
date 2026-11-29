// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Domain;

/// <summary>Catalog of the expected errors of the user aggregate and of the operations around it (the codes are those of Annex C of the spec).</summary>
public static class UserErrors
{
    /// <summary>The user does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error NotFound() => Error.NotFound("User not found");

    /// <summary>The username does not have the required shape.</summary>
    /// <returns>VALIDATION_FAILED on <c>username</c>.</returns>
    public static Error InvalidUsername() =>
        Error.Validation("username", "must be 3 to 64 characters: lowercase letters, digits, dot, dash or underscore", "invalid_username");

    /// <summary>The username of the first administrator does not have the required shape.</summary>
    /// <returns>VALIDATION_FAILED on <c>admin.username</c>.</returns>
    public static Error InvalidAdminUsername() =>
        Error.Validation("admin.username", "must be 3 to 64 characters: lowercase letters, digits, dot, dash or underscore", "invalid_username");

    /// <summary>The username is already taken (reported by the unique index).</summary>
    /// <returns>USERNAME_TAKEN.</returns>
    public static Error UsernameTaken() => Error.From(ErrorCodes.UsernameTaken);

    /// <summary>The username is already taken (reported by the pre-check of the command).</summary>
    /// <param name="username">The normalized username that was requested.</param>
    /// <returns>USERNAME_TAKEN.</returns>
    public static Error UsernameTaken(string username) => Error.From(ErrorCodes.UsernameTaken, detail: $"The username '{username}' is already in use");

    /// <summary>The email address is already used by another user.</summary>
    /// <returns>VALIDATION_FAILED on <c>email</c>.</returns>
    public static Error EmailTaken() => Error.Validation("email", "is already in use", "email_taken");

    /// <summary>A role of the request does not exist.</summary>
    /// <param name="field">The field that holds the role, for example <c>roles[0]</c>.</param>
    /// <returns>VALIDATION_FAILED on <c>{field}.role</c>.</returns>
    public static Error UnknownRole(string field) => Error.Validation($"{field}.role", "unknown role", "unknown_role");

    /// <summary>A branch of the request does not exist.</summary>
    /// <param name="field">The full name of the field that holds the branch.</param>
    /// <returns>VALIDATION_FAILED on <paramref name="field" />.</returns>
    public static Error UnknownBranch(string field) => Error.Validation(field, "unknown branch", "unknown_branch");

    /// <summary>The change would leave the system without an active administrator.</summary>
    /// <returns>LAST_ADMIN.</returns>
    public static Error LastAdmin() => Error.From(ErrorCodes.LastAdmin, detail: "At least one active administrator must remain");

    /// <summary>Service accounts cannot have a PIN.</summary>
    /// <returns>VALIDATION_FAILED on <c>pin</c>.</returns>
    public static Error ServiceAccountCannotHavePin() => Error.Validation("pin", "service accounts cannot have a PIN", "pin_not_allowed");

    /// <summary>The PIN is already used by someone else in the branch.</summary>
    /// <returns>VALIDATION_FAILED on <c>pin</c>.</returns>
    public static Error PinNotAvailable() => Error.Validation("pin", "is not available, choose another one", "pin_not_allowed");

    /// <summary>The PIN of the first administrator is not valid.</summary>
    /// <returns>VALIDATION_FAILED on <c>admin.pin</c>.</returns>
    public static Error InvalidAdminPin() => Error.Validation("admin.pin", "must be 4 to 6 digits and not trivial", "invalid_pin");

    /// <summary>The first-run wizard already created an administrator.</summary>
    /// <returns>SETUP_ALREADY_COMPLETED.</returns>
    public static Error AdministratorAlreadyExists() => Error.From(ErrorCodes.SetupAlreadyCompleted, detail: "An administrator already exists");
}
