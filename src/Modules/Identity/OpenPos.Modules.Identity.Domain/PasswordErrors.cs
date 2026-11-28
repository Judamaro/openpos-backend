// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Domain;

/// <summary>Catalog of the errors of the password and PIN policies (the codes are those of Annex C of the spec).</summary>
public static class PasswordErrors
{
    /// <summary>The password is shorter than the policy minimum.</summary>
    /// <param name="minLength">The minimum length in characters.</param>
    /// <returns>PASSWORD_TOO_SHORT with the minimum as extension.</returns>
    public static Error TooShort(int minLength) =>
        Error.From(ErrorCodes.PasswordTooShort, detail: $"The password must have at least {minLength} characters").WithExtension("min_length", minLength);

    /// <summary>The password is longer than the maximum.</summary>
    /// <param name="maxLength">The maximum length in characters.</param>
    /// <returns>VALIDATION_FAILED on <c>password</c>.</returns>
    public static Error TooLong(int maxLength) => Error.Validation("password", $"must have at most {maxLength} characters", "password_too_long");

    /// <summary>The password appears in the list of compromised passwords.</summary>
    /// <returns>PASSWORD_COMPROMISED.</returns>
    public static Error Compromised() => Error.From(ErrorCodes.PasswordCompromised, detail: "The password appears in a list of compromised passwords");

    /// <summary>The password contains the username.</summary>
    /// <returns>PASSWORD_CONTAINS_USERNAME.</returns>
    public static Error ContainsUsername() => Error.From(ErrorCodes.PasswordContainsUsername, detail: "The password must not contain the username");

    /// <summary>The password contains the business name.</summary>
    /// <returns>PASSWORD_CONTAINS_USERNAME.</returns>
    public static Error ContainsBusinessName() => Error.From(ErrorCodes.PasswordContainsUsername, detail: "The password must not contain the business name");

    /// <summary>The PIN is not 4 to 6 digits.</summary>
    /// <returns>VALIDATION_FAILED on <c>pin</c>.</returns>
    public static Error InvalidPin() => Error.Validation("pin", "must be 4 to 6 digits", "invalid_pin");

    /// <summary>The PIN is too easy to guess.</summary>
    /// <returns>VALIDATION_FAILED on <c>pin</c>.</returns>
    public static Error TrivialPin() => Error.Validation("pin", "is too easy to guess", "trivial_pin");
}
