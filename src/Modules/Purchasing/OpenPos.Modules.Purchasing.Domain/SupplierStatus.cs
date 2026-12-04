// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Purchasing.Domain;

/// <summary>Whether a supplier takes new purchase orders and receipts (COM-01 RN-2).</summary>
public enum SupplierStatus
{
    /// <summary>The supplier operates normally.</summary>
    Active,

    /// <summary>The supplier takes no new orders or receipts; its documents stay readable.</summary>
    Inactive,
}
