// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>Status of a movement reason of the catalog.</summary>
public enum ReasonStatus
{
    /// <summary>It can be used in new movements.</summary>
    Active,

    /// <summary>It is kept for history only.</summary>
    Inactive,
}
