// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Domain;

/// <summary>Catalog of the expected errors of the offline support.</summary>
public static class SyncErrors
{
    /// <summary>The bundle signing key is missing or is not an ECDSA P-256 private key.</summary>
    /// <returns>SYNC_SIGNING_KEY_NOT_CONFIGURED.</returns>
    public static Error SigningKeyNotConfigured() =>
        Error.From(ErrorCodes.SyncSigningKeyNotConfigured, detail: "Sync:BundleSigningKey is not configured (an ECDSA P-256 private key in PEM)");

    /// <summary>The request carries no device token.</summary>
    /// <returns>UNAUTHENTICATED.</returns>
    public static Error DeviceTokenRequired() => Error.From(ErrorCodes.Unauthenticated, detail: "X-Device-Token is required");

    /// <summary>No active terminal has the device token.</summary>
    /// <returns>UNAUTHENTICATED.</returns>
    public static Error InvalidDeviceToken() => Error.From(ErrorCodes.Unauthenticated, detail: "Unknown or revoked device token");

    /// <summary>The business setup has not been completed, so there is nothing to issue.</summary>
    /// <returns>SETUP_REQUIRED.</returns>
    public static Error SetupRequired() => Error.From(ErrorCodes.SetupRequired, detail: "Complete the initial setup first");

    /// <summary>The terminal of the body is not the terminal of the device token.</summary>
    /// <returns>TERMINAL_MISMATCH.</returns>
    public static Error TerminalMismatch() => Error.From(ErrorCodes.TerminalMismatch, detail: "terminal_id is not the terminal of the device token");

    /// <summary>The server cannot take the push now: no free slot, or the lock of the terminal stayed held.</summary>
    /// <param name="retryAfter">When to try again.</param>
    /// <returns>SYNC_BUSY.</returns>
    public static Error Busy(TimeSpan retryAfter) =>
        Error.From(ErrorCodes.SyncBusy, detail: "The server is processing other pushes; send the batch again").WithRetryAfter(retryAfter);

    /// <summary>The pull cursor is not one this server issued.</summary>
    /// <returns>VALIDATION_FAILED.</returns>
    public static Error InvalidCursor() => Error.Validation("since", "is not a valid cursor", "invalid");

    /// <summary>The conflict does not exist.</summary>
    /// <returns>NOT_FOUND.</returns>
    public static Error ConflictNotFound() => Error.NotFound("Sync conflict not found");

    /// <summary>The status or the kind of the list filter is not valid.</summary>
    /// <param name="field">The filter.</param>
    /// <param name="allowed">The accepted values.</param>
    /// <returns>VALIDATION_FAILED.</returns>
    public static Error InvalidFilter(string field, string allowed) => Error.Validation(field, $"must be one of: {allowed}", "invalid");

    /// <summary>A MERGE needs a customer to merge into and the conflict does not point at one.</summary>
    /// <returns>VALIDATION_FAILED.</returns>
    public static Error MergeTargetRequired() => Error.Validation("merge_target_id", "is required: the conflict has no existing customer to merge into", "required");

    /// <summary>KEEP_CLIENT on a redacted conflict whose phone was the withheld field: the phone to keep was removed with the personal data.</summary>
    /// <returns>RESOLUTION_NOT_ALLOWED.</returns>
    public static Error RedactedPhoneCannotBeKept() =>
        Error.From(ErrorCodes.ResolutionNotAllowed, detail: "The personal data of this conflict was redacted, so the phone of the terminal can no longer be kept; use KEEP_SERVER or MERGE");
}
