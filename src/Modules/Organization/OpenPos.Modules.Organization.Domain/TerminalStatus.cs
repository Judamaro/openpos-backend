// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Organization.Domain;

/// <summary>Whether a paired terminal can still authenticate (CFG-04).</summary>
public enum TerminalStatus
{
    /// <summary>The device token is valid.</summary>
    Active,

    /// <summary>The device token was revoked.</summary>
    Revoked,
}
