// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Contracts;

/// <summary>Well-known ids of the customers created by the Customers migration.</summary>
public static class CustomerIds
{
    /// <summary>The system customer "Consumidor final": the default of every sale. It cannot be edited, anonymized or deleted.</summary>
    public static readonly Guid ConsumidorFinal = new("01930000-0000-7000-8000-00000000c001");
}
