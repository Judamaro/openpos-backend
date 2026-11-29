// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Domain;

/// <summary>Whether a denomination is a bill or a coin.</summary>
public enum DenominationType
{
    /// <summary>A banknote.</summary>
    Bill,

    /// <summary>A coin.</summary>
    Coin,
}
