// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain;

/// <summary>One payment as the client sent it, already joined with the payment method of the catalog.</summary>
/// <param name="Id">The client-chosen id.</param>
/// <param name="MethodId">The payment method.</param>
/// <param name="MethodCode">The code of the method at the time of the sale.</param>
/// <param name="MethodName">The name of the method at the time of the sale.</param>
/// <param name="Kind">The kind of the method.</param>
/// <param name="RequiresReference">Whether the method needs a reference.</param>
/// <param name="OpensDrawer">Whether the method opens the cash drawer.</param>
/// <param name="Amount">The amount the payment covers.</param>
/// <param name="TenderedAmount">The money handed over (CASH only).</param>
/// <param name="Reference">The reference (voucher number of the card terminal, transfer number).</param>
/// <param name="ProofAssetId">The optional photo of a transfer proof.</param>
/// <param name="ProviderTransactionId">The provider transaction, for plugins.</param>
/// <param name="CardBrand">The optional card brand (card payments only).</param>
/// <param name="Last4">The optional last four digits of the card (card payments only).</param>
public sealed record PaymentInput(
    Guid? Id,
    Guid MethodId,
    string MethodCode,
    string MethodName,
    PaymentKind Kind,
    bool RequiresReference,
    bool OpensDrawer,
    decimal Amount,
    decimal? TenderedAmount,
    string? Reference,
    Guid? ProofAssetId = null,
    string? ProviderTransactionId = null,
    CardBrand? CardBrand = null,
    string? Last4 = null);
