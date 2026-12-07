// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Application.Bundle;

/// <summary>Public (authenticated by its device token): the signed document a terminal needs to sell without the server (OFF-01 RN-4).</summary>
/// <param name="DeviceToken">The plain device token from the <c>X-Device-Token</c> header.</param>
public sealed record IssueOfflineBundleCommand(string? DeviceToken) : ICommand<SignedBundleDto>;

/// <summary>Public: the public key that verifies the offline bundles, for the terminal to pin when it is paired.</summary>
public sealed record GetBundleKeyQuery : IQuery<BundleKeyDto>;

/// <summary>The offline bundle with its signature.</summary>
/// <param name="Bundle">The bundle as a JSON string; the signature covers its UTF-8 bytes exactly, so it must not be parsed and written back before verifying.</param>
/// <param name="Signature">Base64 of the ECDSA P-256 / SHA-256 signature (IEEE P1363, <c>r || s</c>).</param>
/// <param name="KeyId">Identifier of the signing key (see <c>GET /sync/bundle-key</c>).</param>
public sealed record SignedBundleDto(string Bundle, string Signature, string? KeyId);

/// <summary>The public key of the bundle signature.</summary>
/// <param name="PublicKey">The ECDSA P-256 public key, PEM.</param>
/// <param name="KeyId">Identifier of the key.</param>
/// <param name="Algorithm">The signature algorithm.</param>
public sealed record BundleKeyDto(string PublicKey, string KeyId, string Algorithm);
