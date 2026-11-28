// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Identity.Domain;

/// <summary>Lifecycle state of a user account.</summary>
public enum UserStatus
{
    /// <summary>The account can sign in.</summary>
    Active,

    /// <summary>The account is locked after too many failed attempts until the lock expires or an administrator unlocks it.</summary>
    Locked,

    /// <summary>The account was disabled by an administrator and cannot sign in.</summary>
    Disabled,
}
