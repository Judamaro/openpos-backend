// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Domain;

/// <summary>Whether the customer is a natural person or a company.</summary>
public enum CustomerType
{
    /// <summary>A natural person.</summary>
    Person,

    /// <summary>A company.</summary>
    Company,
}
