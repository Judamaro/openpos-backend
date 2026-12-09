// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sync.Application.Bundle;

/// <summary>Handler of <see cref="IssueOfflineBundleCommand"/>.</summary>
/// <param name="terminals">Resolves the terminal of the device token.</param>
/// <param name="businessSettings">The business settings.</param>
/// <param name="paymentMethods">The payment methods.</param>
/// <param name="offlineUsers">The users that can authenticate offline.</param>
/// <param name="catalog">The position of the catalog.</param>
/// <param name="signer">Signs the bundle.</param>
/// <param name="clock">Source of the current instant.</param>
/// <param name="audit">Audit log.</param>
internal sealed class IssueOfflineBundleCommandHandler(
    ITerminalDirectory terminals,
    IBusinessSettingsReader businessSettings,
    IPaymentMethodCatalog paymentMethods,
    IOfflineUserDirectory offlineUsers,
    ICatalogCursorReader catalog,
    IBundleSigner signer,
    IClock clock,
    IAuditLog audit) : ICommandHandler<IssueOfflineBundleCommand, SignedBundleDto>
{
    /// <summary>Permissions that make a user eligible: whoever can sell or open a cash session.</summary>
    public static readonly string[] EligiblePermissions = [PermissionCodes.SalesCreate, PermissionCodes.CashSessionOpen];

    /// <inheritdoc />
    public async Task<Result<SignedBundleDto>> Handle(IssueOfflineBundleCommand command, CancellationToken cancellationToken)
    {
        var terminal = await TerminalAccess.AuthenticateAsync(terminals, command.DeviceToken, cancellationToken);
        if (terminal.IsFailure)
        {
            return terminal.Error;
        }

        if (!signer.IsConfigured)
        {
            return SyncErrors.SigningKeyNotConfigured();
        }

        var business = await businessSettings.GetAsync(cancellationToken);
        if (business is null)
        {
            return SyncErrors.SetupRequired();
        }

        var info = terminal.Value;
        var methods = await paymentMethods.ListActiveAsync(info.BranchId, cancellationToken);
        var users = await offlineUsers.ListAsync(info.BranchId, EligiblePermissions, cancellationToken);
        var cursor = await catalog.GetLatestCursorAsync(cancellationToken);
        var now = clock.UtcNow;
        var bundle = OfflineBundleBuilder.Build(info, business, methods, users, cursor, now);
        var signature = signer.Sign(bundle);

        // The entry says who got which bundle and for how long; the PIN hashes are never written to the audit trail.
        await audit.RecordAsync(
            new AuditEntry(
                "sync.offline_bundle.issued",
                "terminal",
                info.TerminalId.ToString(),
                After: new { users = users.Count, payment_methods = methods.Count, catalog_cursor = cursor, expires_at = now + SyncLimits.BundleValidity, key_id = signer.KeyId },
                TerminalId: info.TerminalId,
                BranchId: info.BranchId),
            cancellationToken);
        return new SignedBundleDto(bundle, signature, signer.KeyId);
    }
}

/// <summary>Handler of <see cref="GetBundleKeyQuery"/>.</summary>
/// <param name="signer">The bundle signer.</param>
internal sealed class GetBundleKeyQueryHandler(IBundleSigner signer) : IQueryHandler<GetBundleKeyQuery, BundleKeyDto>
{
    /// <inheritdoc />
    public Task<Result<BundleKeyDto>> Handle(GetBundleKeyQuery query, CancellationToken cancellationToken) =>
        Task.FromResult<Result<BundleKeyDto>>(
            signer is { IsConfigured: true, PublicKeyPem: { } pem, KeyId: { } keyId }
                ? new BundleKeyDto(pem, keyId, "ECDSA-P256-SHA256")
                : SyncErrors.SigningKeyNotConfigured());
}
