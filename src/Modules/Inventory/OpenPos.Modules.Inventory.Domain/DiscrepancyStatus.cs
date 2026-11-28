// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Inventory.Domain;

/// <summary>Lifecycle of a stock discrepancy (INV-02 RN-4).</summary>
public enum DiscrepancyStatus
{
    /// <summary>Waiting for a person to reconcile it.</summary>
    Open,

    /// <summary>Reconciled.</summary>
    Resolved,
}
