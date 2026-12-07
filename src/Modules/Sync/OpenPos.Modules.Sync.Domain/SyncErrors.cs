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
}
