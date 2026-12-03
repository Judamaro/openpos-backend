// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Application.Sales;

/// <summary>Response model: a payment of a completed or voided sale (PAG-01).</summary>
/// <param name="Id">The payment.</param>
/// <param name="MethodId">The payment method.</param>
/// <param name="MethodCode">The method code at the time of the sale.</param>
/// <param name="Method">The method name at the time of the sale.</param>
/// <param name="Kind">The kind snapshot.</param>
/// <param name="Amount">The net amount applied to the sale (cash: tendered minus change).</param>
/// <param name="TenderedAmount">The money handed over (cash only).</param>
/// <param name="ChangeAmount">The change returned.</param>
/// <param name="Reference">The reference.</param>
/// <param name="ProofAssetId">The proof of a transfer.</param>
/// <param name="CardBrand">The card brand, if captured.</param>
/// <param name="Last4">The last four digits of the card, if captured.</param>
/// <param name="Status">CAPTURED, PENDING, FAILED or REFUNDED.</param>
/// <param name="OpensDrawer">Whether the client opens the cash drawer for it (ESC p).</param>
public sealed record SalePaymentDto(
    Guid Id,
    Guid MethodId,
    string MethodCode,
    string Method,
    PaymentKind Kind,
    [property: MoneyString] decimal Amount,
    [property: MoneyString] decimal? TenderedAmount,
    [property: MoneyString] decimal ChangeAmount,
    string? Reference,
    Guid? ProofAssetId,
    PaymentStatus Status,
    bool OpensDrawer,
    CardBrand? CardBrand = null,
    string? Last4 = null);
