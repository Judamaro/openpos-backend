// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>Kind of a line of the cash ledger; the type gives the direction of the amount.</summary>
public enum EntryType
{
    /// <summary>A payment received for a sale.</summary>
    SalePayment,

    /// <summary>A payment returned for a sale.</summary>
    SaleRefund,

    /// <summary>Money put in the drawer.</summary>
    MovementIn,

    /// <summary>Money taken out of the drawer.</summary>
    MovementOut,

    /// <summary>A withdrawal to the vault.</summary>
    VaultDrop,

    /// <summary>A payment received on a customer credit account (CLI-04 RN-5); cash ones add to the expected cash.</summary>
    CustomerCreditPayment,
}
