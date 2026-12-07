// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Infrastructure.Services;

/// <summary>Signs bundles with the key of <c>Sync:BundleSigningKey</c>. The public key and its id are derived once per configured value.</summary>
/// <param name="options">The module options.</param>
internal sealed class ConfiguredBundleSigner(IOptionsMonitor<SyncOptions> options) : IBundleSigner
{
    private readonly object _gate = new();
    private (string? Pem, string? PublicKey, string? KeyId) _cached;

    /// <inheritdoc />
    public bool IsConfigured => Current.Pem is not null;

    /// <inheritdoc />
    public string? PublicKeyPem => Current.PublicKey;

    /// <inheritdoc />
    public string? KeyId => Current.KeyId;

    private (string? Pem, string? PublicKey, string? KeyId) Current
    {
        get
        {
            var pem = SyncOptions.NormalizePem(options.CurrentValue.BundleSigningKey);
            lock (_gate)
            {
                if (_cached.Pem is null || _cached.Pem != pem)
                {
                    _cached = pem is not null && BundleSignature.IsValidPrivateKey(pem)
                        ? DeriveKey(pem)
                        : (null, null, null);
                }

                return _cached;
            }
        }
    }

    /// <inheritdoc />
    public string Sign(string bundle) =>
        Current.Pem is { } pem
            ? BundleSignature.Sign(bundle, pem)
            : throw new InvalidOperationException("Sync:BundleSigningKey is not configured.");

    private static (string? Pem, string? PublicKey, string? KeyId) DeriveKey(string pem)
    {
        var publicKey = BundleSignature.PublicKeyPem(pem);
        return (pem, publicKey, BundleSignature.KeyId(publicKey));
    }
}
