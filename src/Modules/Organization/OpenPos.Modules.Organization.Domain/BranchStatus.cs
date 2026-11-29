// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Domain;

/// <summary>Whether a branch is operating (CFG-04).</summary>
public enum BranchStatus
{
    /// <summary>The branch operates normally.</summary>
    Active,

    /// <summary>The branch is closed and takes no new activity.</summary>
    Inactive,
}
