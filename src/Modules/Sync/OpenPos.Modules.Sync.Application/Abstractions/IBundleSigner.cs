// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Application.Abstractions;

/// <summary>Signs offline bundles with the key of <c>Sync:BundleSigningKey</c>, which never leaves the process.</summary>
public interface IBundleSigner
{
    /// <summary>Gets a value indicating whether a valid ECDSA P-256 key is configured.</summary>
    bool IsConfigured { get; }

    /// <summary>Gets the public key in PEM, or null when no valid key is configured.</summary>
    string? PublicKeyPem { get; }

    /// <summary>Gets the identifier of the public key, or null when no valid key is configured.</summary>
    string? KeyId { get; }

    /// <summary>Signs the bundle string.</summary>
    /// <param name="bundle">The bundle JSON exactly as it will be sent.</param>
    /// <returns>The base64 signature.</returns>
    /// <exception cref="InvalidOperationException">No valid key is configured.</exception>
    string Sign(string bundle);
}
