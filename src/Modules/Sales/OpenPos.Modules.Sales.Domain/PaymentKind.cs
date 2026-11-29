// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain;

/// <summary>The kind of a payment method (PAG-01 RN-1), copied into the payment as <c>kind_snapshot</c>.</summary>
public enum PaymentKind
{
    /// <summary>Cash: the only kind that can exceed the pending amount (the excess is change).</summary>
    Cash,

    /// <summary>Card taken on a terminal outside the system; only a reference is stored.</summary>
    Card,

    /// <summary>Bank transfer; needs a reference and may carry a proof of payment.</summary>
    Transfer,

    /// <summary>Voucher or gift card.</summary>
    Voucher,

    /// <summary>Store credit.</summary>
    StoreCredit,

    /// <summary>Any other method.</summary>
    Other,
}
