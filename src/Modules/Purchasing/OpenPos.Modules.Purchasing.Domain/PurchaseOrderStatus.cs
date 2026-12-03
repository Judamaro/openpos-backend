// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Domain;

/// <summary>Lifecycle of a purchase order (COM-02 RN-1).</summary>
public enum PurchaseOrderStatus
{
    /// <summary>Being prepared; the only status in which it can be edited.</summary>
    Draft,

    /// <summary>Approved and sent to the supplier; nothing received yet.</summary>
    Approved,

    /// <summary>Some of the ordered goods were received.</summary>
    PartiallyReceived,

    /// <summary>Every line was received in full; final.</summary>
    Received,

    /// <summary>Abandoned before receiving anything; final.</summary>
    Cancelled,

    /// <summary>Closed by hand with goods still pending; final.</summary>
    Closed,
}
