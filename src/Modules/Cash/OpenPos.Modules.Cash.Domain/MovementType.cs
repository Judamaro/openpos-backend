// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Cash.Domain;

/// <summary>Direction of a cash movement.</summary>
public enum MovementType
{
    /// <summary>Money put in the drawer.</summary>
    In,

    /// <summary>Money taken out of the drawer.</summary>
    Out,
}
