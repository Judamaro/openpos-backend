// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Domain;

/// <summary>Whether a cash register can be used (CFG-04).</summary>
public enum RegisterStatus
{
    /// <summary>The register can be used.</summary>
    Active,

    /// <summary>The register is disabled.</summary>
    Inactive,
}
