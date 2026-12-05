// SPDX-License-Identifier: AGPL-3.0-or-later

namespace OpenPos.Modules.Integrations.Domain;

/// <summary>Status of an installed plugin (API-03 RN-4).</summary>
public enum PluginStatus
{
    /// <summary>Running: its service account works, its subscription receives events and it provides its hooks.</summary>
    Active,

    /// <summary>Switched off by the administrator.</summary>
    Disabled,

    /// <summary>Switched off by the system: its subscription was suspended or a blocking hook timed out five times in a row. Enabling it recovers it.</summary>
    Error,

    /// <summary>Removed; the record only keeps its settings so that a reinstall recovers them.</summary>
    Uninstalled,
}
