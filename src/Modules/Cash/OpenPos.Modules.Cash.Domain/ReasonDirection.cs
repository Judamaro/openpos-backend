// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>Directions a movement reason allows.</summary>
public enum ReasonDirection
{
    /// <summary>Only money put in.</summary>
    In,

    /// <summary>Only money taken out.</summary>
    Out,

    /// <summary>Either direction.</summary>
    Both,
}
