// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>Kind of a payment method (PAG-01 RN-1). Only <see cref="Cash"/> moves the drawer.</summary>
public enum PaymentKind
{
    /// <summary>Cash.</summary>
    Cash,

    /// <summary>Credit or debit card.</summary>
    Card,

    /// <summary>Bank transfer.</summary>
    Transfer,

    /// <summary>Voucher or gift card.</summary>
    Voucher,

    /// <summary>Store credit.</summary>
    StoreCredit,

    /// <summary>Any other kind.</summary>
    Other,
}
