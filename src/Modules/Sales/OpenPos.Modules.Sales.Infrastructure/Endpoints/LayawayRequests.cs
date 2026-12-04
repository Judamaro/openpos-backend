// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Infrastructure.Endpoints;

/// <summary>Request body: start a layaway.</summary>
/// <param name="Payments">The deposit.</param>
/// <param name="ExpiresAt">When the layaway expires; today plus <c>layaway_days</c> when omitted.</param>
public sealed record LayawayRequest(IReadOnlyList<PaymentRequest>? Payments, DateTimeOffset? ExpiresAt);

/// <summary>Request body: payments on a layaway.</summary>
/// <param name="Payments">The payments.</param>
public sealed record LayawayPaymentsRequest(IReadOnlyList<PaymentRequest>? Payments);

/// <summary>Request body: cancel a layaway.</summary>
/// <param name="Reason">Why.</param>
/// <param name="RefundMethodId">A CASH or STORE_CREDIT payment method; cash when omitted.</param>
public sealed record CancelLayawayRequest(string? Reason, Guid? RefundMethodId);

/// <summary>Request body: PATCH /settings/sales.</summary>
/// <param name="LayawayMinDepositPercent">The minimum deposit, 0 to 100.</param>
/// <param name="LayawayDays">The days a layaway lasts, 1 to 365.</param>
public sealed record SalesSettingsRequest([property: MoneyString] decimal? LayawayMinDepositPercent, int? LayawayDays);
