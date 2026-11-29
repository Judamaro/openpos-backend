// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>Status of a payment method.</summary>
public enum PaymentMethodStatus
{
    /// <summary>The method is offered at the point of sale.</summary>
    Active,

    /// <summary>The method is kept for history only.</summary>
    Inactive,
}
