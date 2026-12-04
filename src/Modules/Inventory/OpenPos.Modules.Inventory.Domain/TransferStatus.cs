// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>Lifecycle of a stock transfer between branches (INV-05 RN-1).</summary>
public enum TransferStatus
{
    /// <summary>Prepared; lines can still change and no stock has moved.</summary>
    Draft,

    /// <summary>Stock left the origin branch and is on its way.</summary>
    Dispatched,

    /// <summary>Stock arrived at the destination; final.</summary>
    Received,

    /// <summary>Abandoned before dispatch; final.</summary>
    Cancelled,
}
