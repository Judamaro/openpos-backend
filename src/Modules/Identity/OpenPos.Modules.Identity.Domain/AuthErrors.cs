// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Domain;

/// <summary>Catalog of the expected errors of authentication: credentials, sessions, PIN login and supervisor overrides (the codes are those of Annex C of the spec).</summary>
public static class AuthErrors
{
    /// <summary>The request carries no valid authentication.</summary>
    /// <returns>UNAUTHENTICATED.</returns>
    public static Error Unauthenticated() => Error.From(ErrorCodes.Unauthenticated);

    /// <summary>The user name or password is wrong, or the account cannot sign in.</summary>
    /// <returns>INVALID_CREDENTIALS.</returns>
    public static Error InvalidCredentials() => Error.From(ErrorCodes.InvalidCredentials);

    /// <summary>The current password given to change the password is wrong.</summary>
    /// <returns>INVALID_CREDENTIALS.</returns>
    public static Error WrongCurrentPassword() => Error.From(ErrorCodes.InvalidCredentials, detail: "The current password is not correct");

    /// <summary>The account came from a data import and has no usable password: an administrator must reset it.</summary>
    /// <returns>PASSWORD_RESET_REQUIRED.</returns>
    public static Error PasswordResetRequired() =>
        Error.From(ErrorCodes.PasswordResetRequired, detail: "The password of this account was not carried over by the data import; ask an administrator to reset it");

    /// <summary>The account is locked after too many failed attempts.</summary>
    /// <returns>ACCOUNT_LOCKED.</returns>
    public static Error AccountLocked() => Error.From(ErrorCodes.AccountLocked, detail: "The account is locked after too many failed attempts");

    /// <summary>The IP address is blocked for password login after too many failures.</summary>
    /// <param name="retryAfter">How long until the block lifts.</param>
    /// <returns>RATE_LIMITED with a retry-after hint.</returns>
    public static Error AddressRateLimited(TimeSpan retryAfter) =>
        Error.From(ErrorCodes.RateLimited, detail: "Too many failed sign-in attempts from this address").WithRetryAfter(retryAfter);

    /// <summary>The refresh token is unknown, expired or revoked.</summary>
    /// <returns>UNAUTHENTICATED.</returns>
    public static Error InvalidRefreshToken() => Error.From(ErrorCodes.Unauthenticated, detail: "The refresh token is not valid");

    /// <summary>The session of the refresh token cannot be used any more (user disabled or session ended).</summary>
    /// <returns>UNAUTHENTICATED.</returns>
    public static Error SessionNoLongerValid() => Error.From(ErrorCodes.Unauthenticated, detail: "The session is no longer valid");

    /// <summary>A refresh token that was already used was presented again; the whole session was revoked.</summary>
    /// <returns>REFRESH_REUSED.</returns>
    public static Error RefreshReused() => Error.From(ErrorCodes.RefreshReused, detail: "The refresh token was already used; the session was revoked");

    /// <summary>PIN login needs the device token of an active terminal.</summary>
    /// <returns>PIN_NOT_ALLOWED_ON_DEVICE.</returns>
    public static Error PinLoginRequiresTerminal() =>
        Error.From(ErrorCodes.PinNotAllowedOnDevice, detail: "PIN login requires the X-Device-Token of an active terminal");

    /// <summary>The operation needs the device token of an active terminal.</summary>
    /// <returns>UNAUTHENTICATED.</returns>
    public static Error DeviceTokenRequired() => Error.From(ErrorCodes.Unauthenticated, detail: "A valid X-Device-Token of an active terminal is required");

    /// <summary>PIN login is locked on the terminal after too many wrong PINs.</summary>
    /// <returns>PIN_LOCKED_ON_TERMINAL.</returns>
    public static Error PinLockedOnTerminal() =>
        Error.From(ErrorCodes.PinLockedOnTerminal, detail: "Too many wrong PINs on this terminal; sign in with your password");

    /// <summary>The supervisor override is locked after too many wrong PINs.</summary>
    /// <returns>PIN_LOCKED_ON_TERMINAL.</returns>
    public static Error OverridePinLocked() => Error.From(ErrorCodes.PinLockedOnTerminal, detail: "Too many wrong PINs; try again later");

    /// <summary>The supervisor could not authorize the action (unknown, wrong PIN or without the permission).</summary>
    /// <returns>OVERRIDE_INVALID.</returns>
    public static Error OverrideNotAuthorized() => Error.From(ErrorCodes.OverrideInvalid, detail: "The supervisor could not authorize this action");

    /// <summary>The override token is unknown, expired, used or issued for another permission.</summary>
    /// <returns>OVERRIDE_INVALID.</returns>
    public static Error OverrideTokenInvalid() =>
        Error.From(ErrorCodes.OverrideInvalid, detail: "The override token is invalid, expired, already used or issued for another permission");
}
