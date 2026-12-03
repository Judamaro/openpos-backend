// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Sales.Domain;

/// <summary>The brand of the card used on an external terminal (PAG-05 RN-1). It is metadata only: the system never sees the card number.</summary>
public enum CardBrand
{
    /// <summary>Visa.</summary>
    Visa,

    /// <summary>Mastercard.</summary>
    Mastercard,

    /// <summary>American Express.</summary>
    Amex,

    /// <summary>Diners Club.</summary>
    Diners,

    /// <summary>Discover.</summary>
    Discover,

    /// <summary>JCB.</summary>
    Jcb,

    /// <summary>Any other brand.</summary>
    Other,
}
