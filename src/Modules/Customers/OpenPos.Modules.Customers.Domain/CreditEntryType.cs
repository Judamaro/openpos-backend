// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Customers.Domain;

/// <summary>The kind of a line of the credit ledger of a customer (CLI-04 RN-2).</summary>
public enum CreditEntryType
{
    /// <summary>A sale paid with a STORE_CREDIT method: the customer owes more.</summary>
    Charge,

    /// <summary>A payment ("abono") of the customer: the customer owes less.</summary>
    Payment,

    /// <summary>The reversal of the charge of a voided sale: the customer owes less.</summary>
    Reversal,

    /// <summary>A manual correction, positive (owes more) or negative (owes less), always with a reason.</summary>
    Adjustment,
}
