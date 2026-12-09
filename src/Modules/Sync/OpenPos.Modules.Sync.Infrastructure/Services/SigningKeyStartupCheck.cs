// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Services;

/// <summary>Warns at startup when <c>Sync:BundleSigningKey</c> is missing or invalid: terminals cannot get an offline bundle.</summary>
/// <param name="signer">The bundle signer.</param>
/// <param name="logger">The logger.</param>
internal sealed class SigningKeyStartupCheck(IBundleSigner signer, ILogger<SigningKeyStartupCheck> logger) : IHostedService
{
    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!signer.IsConfigured)
        {
            logger.LogWarning(
                "Sync:BundleSigningKey is not set (or is not an ECDSA P-256 private key in PEM): terminals cannot get an offline bundle and GET /api/v1/sync/bundle-key answers 503. Generate one with: openssl ecparam -name prime256v1 -genkey -noout | openssl pkcs8 -topk8 -nocrypt");
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
