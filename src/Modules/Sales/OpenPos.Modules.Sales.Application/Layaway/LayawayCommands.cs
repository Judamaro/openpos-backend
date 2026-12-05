// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Layaway;

/// <summary>
/// POST /sales/{id}/layaway (PAG-03 RN-1): DRAFT to PARTIALLY_PAID with a deposit. Reprices and freezes the sale, reserves its stock and records the deposit in
/// the cash session of the sale. Retries with the same <c>Idempotency-Key</c> return the same sale.
/// </summary>
/// <param name="SaleId">The sale.</param>
/// <param name="ExpectedVersion">The version the client saw (<c>If-Match</c>).</param>
/// <param name="Payments">The deposit: at most 5 payments, none STORE_CREDIT.</param>
/// <param name="ExpiresAt">When the layaway expires; today plus <c>layaway_days</c> when omitted.</param>
/// <param name="IdempotencyKey">The idempotency key.</param>
public sealed record StartLayawayCommand(Guid SaleId, int ExpectedVersion, IReadOnlyList<PaymentRequest> Payments, DateTimeOffset? ExpiresAt, string? IdempotencyKey)
    : ICommand<SaleDto>, IIdempotentCommand;

/// <summary>
/// POST /sales/{id}/payments (PAG-03 RN-3): payments on a layaway, received in the open cash session of the caller's register (any register of the branch of
/// the sale). When they reach the pending amount the sale is completed in the same transaction.
/// </summary>
/// <param name="SaleId">The sale.</param>
/// <param name="ExpectedVersion">The version the client saw (<c>If-Match</c>).</param>
/// <param name="Payments">The payments: at most 5, none STORE_CREDIT.</param>
/// <param name="IdempotencyKey">The idempotency key.</param>
public sealed record AddLayawayPaymentsCommand(Guid SaleId, int ExpectedVersion, IReadOnlyList<PaymentRequest> Payments, string? IdempotencyKey)
    : ICommand<SaleDto>, IIdempotentCommand;

/// <summary>
/// POST /sales/{id}/cancel-layaway (PAG-03 RN-6): PARTIALLY_PAID to CANCELLED. Releases the reservation and returns what was paid: cash leaves the open
/// session of the caller, or everything is credited to the customer account when <paramref name="RefundMethodId"/> is a STORE_CREDIT method.
/// </summary>
/// <param name="SaleId">The sale.</param>
/// <param name="ExpectedVersion">The version the client saw (<c>If-Match</c>).</param>
/// <param name="Reason">Why the layaway is cancelled.</param>
/// <param name="RefundMethodId">A CASH or STORE_CREDIT method; cash when omitted.</param>
/// <param name="IdempotencyKey">The idempotency key.</param>
[Audited(PermissionCodes.SalesLayawayCancel)]
public sealed record CancelLayawayCommand(Guid SaleId, int ExpectedVersion, string? Reason, Guid? RefundMethodId, string? IdempotencyKey)
    : ICommand<SaleDto>, IIdempotentCommand;

/// <summary>GET /settings/sales.</summary>
public sealed record GetSalesSettingsQuery : IQuery<SalesSettingsDto>;

/// <summary>PATCH /settings/sales (PAG-03 RN-7): the layaway rules; a field that is not sent keeps its value.</summary>
/// <param name="LayawayMinDepositPercent">The minimum deposit as a percentage of the total (0 to 100).</param>
/// <param name="LayawayDays">The days a layaway lasts when it gives no expiry (1 to 365).</param>
public sealed record UpdateSalesSettingsCommand([property: MoneyString] decimal? LayawayMinDepositPercent, int? LayawayDays) : ICommand<SalesSettingsDto>;

/// <summary>Response model: the sales settings.</summary>
/// <param name="LayawayMinDepositPercent">The minimum deposit of a layaway, as a percentage of the total.</param>
/// <param name="LayawayDays">The default days of a layaway.</param>
/// <param name="Version">The version of the settings row (0 while nothing is stored).</param>
public sealed record SalesSettingsDto([property: MoneyString] decimal LayawayMinDepositPercent, int LayawayDays, int Version) : IVersioned
{
    /// <summary>Maps the settings.</summary>
    /// <param name="settings">The settings.</param>
    /// <param name="stored">Whether the row exists in the database.</param>
    /// <returns>The DTO.</returns>
    public static SalesSettingsDto From(SalesSettings settings, bool stored) => new(settings.LayawayMinDepositPercent, settings.LayawayDays, stored ? settings.Version : 0);
}

/// <summary>Persistence port of the single-row sales settings.</summary>
public interface ISalesSettingsStore
{
    /// <summary>The stored settings (not tracked) or the defaults when the row does not exist.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The settings and whether the row exists.</returns>
    Task<(SalesSettings Settings, bool Stored)> GetAsync(CancellationToken cancellationToken);

    /// <summary>The row, created with the defaults when missing, tracked for update (call <see cref="SaveAsync"/> afterwards).</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tracked settings.</returns>
    Task<SalesSettings> GetForUpdateAsync(CancellationToken cancellationToken);

    /// <summary>Persists the tracked settings.</summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when saved.</returns>
    Task SaveAsync(CancellationToken cancellationToken);
}
