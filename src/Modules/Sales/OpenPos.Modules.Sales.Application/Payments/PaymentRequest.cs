// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Payments;

/// <summary>One payment of <c>POST /sales/{id}/complete</c>: the client chooses the id (UUIDv7), so a retried request cannot duplicate it.</summary>
/// <param name="Id">The client-chosen id.</param>
/// <param name="MethodId">The payment method.</param>
/// <param name="Amount">The amount the payment covers.</param>
/// <param name="TenderedAmount">The money handed over (CASH only).</param>
/// <param name="Reference">The reference of the card terminal voucher or the transfer; never card data.</param>
/// <param name="ProofAssetId">The optional photo of the transfer proof (an asset of the asset store).</param>
/// <param name="ProviderTransactionId">The provider transaction, for plugin methods.</param>
/// <param name="CardBrand">The optional card brand (VISA, MASTERCARD, AMEX, DINERS, DISCOVER, JCB or OTHER); card methods only.</param>
/// <param name="Last4">The optional last four digits of the card; never the card number.</param>
public sealed record PaymentRequest(
    [property: ClientGeneratedId] Guid? Id,
    Guid MethodId,
    [property: MoneyString] decimal Amount,
    [property: MoneyString] decimal? TenderedAmount,
    string? Reference,
    Guid? ProofAssetId,
    string? ProviderTransactionId,
    string? CardBrand = null,
    string? Last4 = null);
